import type { Env } from "../types";

export const VERSIONED_CACHE_TTL = 7200; // 2 hours
export const SHARED_MEDIA_CACHE_TTL = 2592000; // 30 days (immutable)
export const ACTIVE_VERSION_KV_KEY = "active_version";
const SINGLETON_CONTAINER_NAME = "singleton";

// Isolate-local 30s memoization to cut KV read volume on hot Workers
let cachedVersion: { value: string; expiresAt: number } | null = null;
// Isolate-local 30s positive memoization for table completion flag (`_ready.json`)
let cachedTablesReady: { version: string; expiresAt: number } | null = null;
// Isolate-local 60s debounce to avoid flooding WARM_QUEUE with duplicate table_unpack jobs
const lastTableUnpackEnqueueAt = new Map<string, number>();

export function buildVersionedKey(prefix: string, version: string, category: string, key: string): string {
  const p = prefix.replace(/^\/+|\/+$/g, "");
  const v = version.replace(/^\/+|\/+$/g, "");
  const c = category.replace(/^\/+|\/+$/g, "");
  const k = key.replace(/\\/g, "/").replace(/^\/+/, "");
  const suffix = k ? `v/${v}/${c}/${k}` : `v/${v}/${c}`;
  return p ? `${p}/${suffix}` : suffix;
}

export function buildSharedKey(prefix: string, category: string, key: string): string {
  const p = prefix.replace(/^\/+|\/+$/g, "");
  const c = category.replace(/^\/+|\/+$/g, "");
  const k = key.replace(/\\/g, "/").replace(/^\/+/, "");
  const suffix = k ? `shared/${c}/${k}` : `shared/${c}`;
  return p ? `${p}/${suffix}` : suffix;
}

export async function getActiveVersion(env: Env): Promise<string> {
  const now = Date.now();
  if (cachedVersion && cachedVersion.expiresAt > now) {
    return cachedVersion.value;
  }

  const fromKv = await env.META_KV.get(ACTIVE_VERSION_KV_KEY);
  if (fromKv) {
    cachedVersion = { value: fromKv, expiresAt: now + 30_000 };
    return fromKv;
  }

  // First-boot fallback: query Container /version and persist in KV
  const resp = await forwardToContainer(env, new Request("http://container/version"));
  if (!resp.ok) {
    throw new Error(`Failed to resolve initial game version from container: ${resp.status}`);
  }
  const version = (await resp.text()).trim();
  if (version) {
    await env.META_KV.put(ACTIVE_VERSION_KV_KEY, version);
    cachedVersion = { value: version, expiresAt: now + 30_000 };
  }
  return version;
}

export function invalidateLocalVersionCache(): void {
  cachedVersion = null;
  cachedTablesReady = null;
}

/**
 * Checks whether all DataTables for `version` have been fully unpacked and verified in R2
 * (`v/{version}/table/_ready.json`). Positive results are memoized per isolate for 30s.
 */
export async function areTablesReadyInR2(env: Env, version: string): Promise<boolean> {
  if (!version) return false;
  const now = Date.now();
  if (cachedTablesReady && cachedTablesReady.version === version && cachedTablesReady.expiresAt > now) {
    return true;
  }

  const readyKey = buildVersionedKey(env.R2_KEY_PREFIX, version, "table", "_ready.json");
  const head = await env.R2_BUCKET.head(readyKey);
  if (head) {
    cachedTablesReady = { version, expiresAt: now + 30_000 };
    return true;
  }
  return false;
}

/**
 * Enqueues a debounced `table_unpack` message on `WARM_QUEUE` so the Queue consumer triggers
 * full table unpacking + verification asynchronously without blocking user requests.
 */
export function enqueueTableUnpack(
  env: Env,
  ctx: Pick<ExecutionContext, "waitUntil">,
  version: string
): void {
  const now = Date.now();
  const last = lastTableUnpackEnqueueAt.get(version) ?? 0;
  if (now - last < 60_000) {
    return;
  }
  lastTableUnpackEnqueueAt.set(version, now);
  ctx.waitUntil(env.WARM_QUEUE.send({ type: "table_unpack", version }));
}

/**
 * Routes requests through the single `UnpackContainer` Durable Object (`max_instances = 1`),
 * preserving per-key single-flight coalescing inside the DO while never exceeding container capacity.
 */
export async function forwardToContainer(
  env: Env,
  request: Request,
  _shardKey = "default"
): Promise<Response> {
  const id = env.UNPACK_DO.idFromName(SINGLETON_CONTAINER_NAME);
  const stub = env.UNPACK_DO.get(id);

  // Brief retry only for transient container capacity errors (e.g. rolling deploy overlap)
  const canRetry = request.method === "GET" || request.method === "HEAD";
  for (let attempt = 0; ; attempt++) {
    try {
      return await stub.fetch(request);
    } catch (err) {
      const msg = err instanceof Error ? err.message : String(err);
      if (canRetry && attempt < 2 && msg.includes("Maximum number of running container instances exceeded")) {
        await new Promise((r) => setTimeout(r, 500 * (attempt + 1)));
        continue;
      }
      throw err;
    }
  }
}

export interface ServeR2Options {
  r2Key: string;
  contentType: string;
  cacheControl: string;
  downloadFileName?: string;
  inline?: boolean;
  /** Skip caches.default (e.g. for large range-streamed video files) */
  skipEdgeCache?: boolean;
  /** Optional Range header for R2 native 206 Partial Content */
  rangeHeader?: string | null;
}

function parseRangeHeader(rangeHeader: string): R2Range | undefined {
  const match = /^bytes=(\d*)-(\d*)$/i.exec(rangeHeader.trim());
  if (!match) return undefined;
  const [, startStr, endStr] = match;
  if (startStr && endStr) {
    const start = Number(startStr);
    const end = Number(endStr);
    if (end >= start) return { offset: start, length: end - start + 1 };
  } else if (startStr) {
    return { offset: Number(startStr) };
  } else if (endStr) {
    return { suffix: Number(endStr) };
  }
  return undefined;
}

/**
 * Fast-path reader: checks Edge Cache (`caches.default`) -> R2 Binding (`env.R2_BUCKET.get`).
 * Returns `null` on cold miss so caller can fall back to the .NET Container.
 */
export async function tryServeFromEdgeOrR2(
  request: Request,
  ctx: Pick<ExecutionContext, "waitUntil">,
  env: Env,
  opts: ServeR2Options
): Promise<Response | null> {
  const edgeCache = caches.default;
  const edgeCacheKey = new Request(`https://r2-cache.internal/${opts.r2Key}`, { method: "GET" });

  if (!opts.skipEdgeCache && !opts.rangeHeader) {
    const cached = await edgeCache.match(edgeCacheKey);
    if (cached) {
      return cached;
    }
  }

  const parsedRange = opts.rangeHeader ? parseRangeHeader(opts.rangeHeader) : undefined;
  const obj = await env.R2_BUCKET.get(opts.r2Key, parsedRange ? { range: parsedRange } : undefined);
  if (!obj) {
    return null;
  }

  const headers = new Headers();
  headers.set("Content-Type", obj.httpMetadata?.contentType || opts.contentType);
  headers.set("Cache-Control", opts.cacheControl);
  headers.set("Accept-Ranges", "bytes");
  headers.set("ETag", obj.httpEtag);
  if (opts.downloadFileName) {
    const disp = opts.inline ? "inline" : "attachment";
    headers.set("Content-Disposition", `${disp}; filename*=UTF-8''${encodeURIComponent(opts.downloadFileName)}`);
  }

  let status = 200;
  if (parsedRange && obj.range && "offset" in obj.range && obj.range.offset !== undefined) {
    const start = obj.range.offset;
    const length = obj.range.length ?? obj.size - start;
    const end = start + length - 1;
    headers.set("Content-Range", `bytes ${start}-${end}/${obj.size}`);
    headers.set("Content-Length", String(length));
    status = 206;
  } else {
    headers.set("Content-Length", String(obj.size));
  }

  const response = new Response(obj.body, { status, headers });

  if (!opts.skipEdgeCache && status === 200 && obj.size <= 20 * 1024 * 1024) {
    ctx.waitUntil(edgeCache.put(edgeCacheKey, response.clone()));
  }

  return response;
}
