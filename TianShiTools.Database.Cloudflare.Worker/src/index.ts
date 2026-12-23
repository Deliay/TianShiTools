import { Hono } from "hono";
import { cors } from "hono/cors";
import type { Env, WarmQueueMessage } from "./types";
import { computeFolderKey, computeShardId, sha256Hex } from "./utils/hash";
import {
  areTablesReadyInR2,
  buildSharedKey,
  buildVersionedKey,
  enqueueTableUnpack,
  forwardToContainer,
  getActiveVersion,
  SHARED_MEDIA_CACHE_TTL,
  tryServeFromEdgeOrR2,
  VERSIONED_CACHE_TTL,
} from "./utils/cache";
import {
  BRIEF_ALLOWED_FIELDS,
  extractBriefList,
  extractTopLevelKeys,
  extractTopLevelProperty,
} from "./utils/tableSlice";
import { handleGameConfig, handleNetworkConfig } from "./routes/gameVersion";
import { handleEdgeI18nSearch } from "./routes/search";
import { handleWarmQueue } from "./consumers/warmQueue";

export { UnpackContainer } from "./durable/unpackContainer";
export { VersionSyncWorkflow } from "./workflows/versionSync";

const app = new Hono<{ Bindings: Env }>();

app.use("*", cors());

app.get("/health", (c) => c.text("Healthy", 200));

// --- Pure Edge GameVersion routes (0 container wakeups) ---
app.get("/version", async (c) => {
  const version = await getActiveVersion(c.env);
  return new Response(version, {
    status: 200,
    headers: {
      "Content-Type": "text/plain; charset=utf-8",
      "Cache-Control": "public, max-age=60",
      ETag: `"${version}-version"`,
    },
  });
});

app.get("/game/network-config", (c) => handleNetworkConfig(c.env, c.executionCtx));
app.get("/game/game-config", (c) => handleGameConfig(c.env, c.executionCtx));

// --- Versioned DataTable routes (0 dynamic container unpacking; Worker slices & persists derived views) ---
async function handleTableMiss(
  env: Env,
  ctx: Pick<ExecutionContext, "waitUntil">,
  version: string
): Promise<Response> {
  if (await areTablesReadyInR2(env, version)) {
    return new Response("Not Found", { status: 404 });
  }

  enqueueTableUnpack(env, ctx, version);
  return new Response(`Tables for version ${version} are being unpacked, please retry later.`, {
    status: 503,
    headers: {
      "Content-Type": "text/plain; charset=utf-8",
      "Retry-After": "30",
    },
  });
}

function buildAndPersistDerivedJsonResponse(
  env: Env,
  ctx: Pick<ExecutionContext, "waitUntil">,
  r2Key: string,
  payload: Uint8Array,
  downloadFileName: string,
  etag: string
): Response {
  const headers = new Headers({
    "Content-Type": "application/json",
    "Cache-Control": `public, max-age=${VERSIONED_CACHE_TTL}`,
    "Content-Length": String(payload.byteLength),
    "Accept-Ranges": "bytes",
    ETag: `"${etag}"`,
    "Content-Disposition": `attachment; filename*=UTF-8''${encodeURIComponent(downloadFileName)}`,
  });

  const response = new Response(payload, { status: 200, headers });
  const edgeCacheKey = new Request(`https://r2-cache.internal/${r2Key}`, { method: "GET" });

  ctx.waitUntil(
    Promise.all([
      env.R2_BUCKET.put(r2Key, payload, { httpMetadata: { contentType: "application/json" } }),
      payload.byteLength <= 20 * 1024 * 1024 ? caches.default.put(edgeCacheKey, response.clone()) : Promise.resolve(),
    ])
  );

  return response;
}

app.get("/table", async (c) => {
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "meta", "tables.json");
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: "tables.json",
  });
  return hit ?? handleTableMiss(c.env, c.executionCtx, version);
});

app.get("/table/:table/all", async (c) => {
  const table = c.req.param("table");
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "table", `${table}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: `${table}.json`,
  });
  return hit ?? handleTableMiss(c.env, c.executionCtx, version);
});

app.get("/table/:table/brief", async (c) => {
  const table = c.req.param("table");
  if (!Object.prototype.hasOwnProperty.call(BRIEF_ALLOWED_FIELDS, table)) {
    return c.notFound();
  }

  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "table", `${table}_brief.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: `${table}_brief.json`,
  });
  if (hit) return hit;

  const fullTableKey = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "table", `${table}.json`);
  const fullObj = await c.env.R2_BUCKET.get(fullTableKey);
  if (!fullObj) {
    return handleTableMiss(c.env, c.executionCtx, version);
  }

  const briefBytes = await extractBriefList(fullObj.body, table);
  if (!briefBytes) {
    return c.notFound();
  }

  return buildAndPersistDerivedJsonResponse(
    c.env,
    c.executionCtx,
    r2Key,
    briefBytes,
    `${table}_brief.json`,
    `${version}-${table}-brief`
  );
});

app.get("/table/:table/:key", async (c) => {
  const table = c.req.param("table");
  const key = c.req.param("key");
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "table", `item/${table}/${key}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: `${table}_${key}.json`,
  });
  if (hit) return hit;

  const fullTableKey = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "table", `${table}.json`);
  const fullObj = await c.env.R2_BUCKET.get(fullTableKey);
  if (!fullObj) {
    return handleTableMiss(c.env, c.executionCtx, version);
  }

  const itemBytes = await extractTopLevelProperty(fullObj.body, key);
  if (!itemBytes) {
    return c.notFound();
  }

  return buildAndPersistDerivedJsonResponse(
    c.env,
    c.executionCtx,
    r2Key,
    itemBytes,
    `${table}_${key}.json`,
    `${version}-${table}-${key}`
  );
});

app.get("/table/:table", async (c) => {
  const table = c.req.param("table");
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "table", `${table}_keys.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: `${table}_keys.json`,
  });
  if (hit) return hit;

  const fullTableKey = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "table", `${table}.json`);
  const fullObj = await c.env.R2_BUCKET.get(fullTableKey);
  if (!fullObj) {
    return handleTableMiss(c.env, c.executionCtx, version);
  }

  const keysBytes = await extractTopLevelKeys(fullObj.body);
  if (!keysBytes) {
    return c.notFound();
  }

  return buildAndPersistDerivedJsonResponse(
    c.env,
    c.executionCtx,
    r2Key,
    keysBytes,
    `${table}_keys.json`,
    `${version}-${table}-keys`
  );
});

// --- Versioned I18n routes (with zero-container sharded edge lookup!) ---
app.get("/i18n", async (c) => {
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "meta", "i18n-locales.json");
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: "i18n.json",
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `i18n:locales:${version}`);
});

app.get("/i18n/search/:searchTables/:criteria{.+}", async (c) => {
  const rawTables = c.req.param("searchTables");
  const criteria = c.req.param("criteria");
  const normalizedTables =
    rawTables === "all"
      ? "all"
      : Array.from(new Set(rawTables.split(",").map((s) => s.trim()).filter(Boolean)))
          .sort()
          .join(",");

  const searchHash = await sha256Hex(`${normalizedTables}\0${criteria}`);
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "i18n", `search/${searchHash}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  if (hit) return hit;

  // Strictly Edge D1 FTS5 search: never wakes Container or scans R2 tables
  return handleEdgeI18nSearch(
    c.env,
    c.executionCtx,
    version,
    normalizedTables,
    criteria,
    r2Key
  );
});

app.get("/i18n/dict/:locale/table/:table/all", async (c) => {
  const locale = c.req.param("locale");
  const table = c.req.param("table");
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "i18n", `dict/${locale}/${table}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: `language-dict-${locale}-${table}.json`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `i18n:dict:${locale}:${table}`);
});

app.get("/i18n/dict/:locale/table/:table/:key", async (c) => {
  const locale = c.req.param("locale");
  const table = c.req.param("table");
  const key = c.req.param("key");
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "i18n", `dict/${locale}/${table}/${key}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
    downloadFileName: `language-dict-${locale}-${table}_${key}.json`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `i18n:dict:${locale}:${table}:${key}`);
});

app.get("/i18n/:locale/:key", async (c) => {
  const locale = c.req.param("locale");
  const key = c.req.param("key");
  const version = await getActiveVersion(c.env);
  const shardCount = Number(c.env.I18N_SHARD_COUNT || "256");
  const shardId = computeShardId(key, shardCount);
  const shardKey = buildVersionedKey(c.env.R2_KEY_PREFIX, version, `i18n/shards/${locale}`, `${shardId}.json`);

  const shardResp = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key: shardKey,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });

  if (shardResp) {
    const dict = (await shardResp.json()) as Record<string, string | null>;
    if (Object.prototype.hasOwnProperty.call(dict, key) && dict[key] !== null) {
      return new Response(dict[key]!, {
        status: 200,
        headers: {
          "Content-Type": "text/plain; charset=utf-8",
          "Cache-Control": `public, max-age=${VERSIONED_CACHE_TTL}`,
          ETag: `"${version}-${locale}-${key}"`,
        },
      });
    }
    return c.notFound();
  }

  return forwardToContainer(c.env, c.req.raw, `i18n:${locale}:${shardId}`);
});

// --- Bundle routes (trees versioned, extracted WebP images cross-version shared!) ---
app.get("/vfs/Bundle/extractable_types", () => {
  return new Response(JSON.stringify([".png", ".tga"]), {
    status: 200,
    headers: {
      "Content-Type": "application/json",
      "Cache-Control": `public, max-age=${VERSIONED_CACHE_TTL}`,
    },
  });
});

app.get("/vfs/Bundle/tree/:folder{.*}?", async (c) => {
  const folder = c.req.param("folder") ?? "";
  const version = await getActiveVersion(c.env);
  const folderKey = await computeFolderKey(folder);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "vfs/bundle/tree", `${folderKey}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `bundle:tree:${folderKey}`);
});

app.get("/vfs/Bundle/files/:folder{.+}", async (c) => {
  const folder = c.req.param("folder");
  const version = await getActiveVersion(c.env);
  const folderKey = await computeFolderKey(folder);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "vfs/bundle/files", `${folderKey}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `bundle:files:${folderKey}`);
});

// Cross-version shared image track: ZERO KV lookup!
app.get("/vfs/Bundle/file/:file{.+}", async (c) => {
  const rawFile = c.req.param("file").replace(/\\/g, "/").replace(/^\/+/, "");
  const webpPath = rawFile.replace(/\.[^/.]+$/, ".webp");
  const r2Key = buildSharedKey(c.env.R2_KEY_PREFIX, "bundle", webpPath);
  const fileName = webpPath.split("/").pop() || "image.webp";

  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "image/webp",
    cacheControl: `public, max-age=${SHARED_MEDIA_CACHE_TTL}, immutable`,
    downloadFileName: fileName,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `bundle:file:${webpPath}`);
});

// --- Audio routes (metadata versioned, MP3 outputs cross-version shared!) ---
app.get("/audios/dialogs", async (c) => {
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "audio", "languages.json");
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:langs:${version}`);
});

app.get("/audios/dialogs/files", async (c) => {
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "audio", "dialogs/files.json");
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:dialog-files:${version}`);
});

app.get("/audios/dialogs/file/:language/:path{.+}", async (c) => {
  const language = c.req.param("language");
  const normalizedPath = c.req.param("path").replace(/\\/g, "/").replace(/^\/+/, "");
  const r2Key = buildSharedKey(c.env.R2_KEY_PREFIX, "audio", `dialogs/file/${language}/${normalizedPath}.mp3`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "audio/mp3",
    cacheControl: `public, max-age=${SHARED_MEDIA_CACHE_TTL}, immutable`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:dialog:${language}:${normalizedPath}`);
});

app.get("/audios/dialogs/vo/:language/:voId{.+}", async (c) => {
  const language = c.req.param("language");
  const normalizedVoId = c.req.param("voId").replace(/\\/g, "/").replace(/^\/+/, "");
  const r2Key = buildSharedKey(c.env.R2_KEY_PREFIX, "audio", `dialogs/vo/${language}/${normalizedVoId}.mp3`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "audio/mp3",
    cacheControl: `public, max-age=${SHARED_MEDIA_CACHE_TTL}, immutable`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:vo:${language}:${normalizedVoId}`);
});

app.get("/audios/pck/wem/:hash/mp3", async (c) => {
  const hash = c.req.param("hash");
  const r2Key = buildSharedKey(c.env.R2_KEY_PREFIX, "audio", `wem/${hash}.mp3`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "audio/mp3",
    cacheControl: `public, max-age=${SHARED_MEDIA_CACHE_TTL}, immutable`,
    downloadFileName: `wem-${hash}.mp3`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:wem:${hash}`);
});

app.get("/audios/music/spaceship", async (c) => {
  const locale = c.req.query("locale") || "CN";
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "audio", `music/spaceship-list-${locale}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:spaceship-list:${locale}`);
});

app.get("/audios/music/spaceship/:itemId{.+}", async (c) => {
  const itemId = c.req.param("itemId");
  const fileName = itemId.split("/").pop() || itemId;
  const r2Key = buildSharedKey(c.env.R2_KEY_PREFIX, "audio", `music/spaceship/${fileName}.mp3`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "audio/mp3",
    cacheControl: `public, max-age=${SHARED_MEDIA_CACHE_TTL}, immutable`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:spaceship:${fileName}`);
});

app.get("/audios/music/maps", async (c) => {
  const locale = c.req.query("locale") || "CN";
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "audio", `music/maps-list-${locale}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:maps:${locale}`);
});

app.get("/audios/music/maps/:levelId", async (c) => {
  const levelId = c.req.param("levelId");
  const locale = c.req.query("locale") || "CN";
  const version = await getActiveVersion(c.env);
  const r2Key = buildVersionedKey(c.env.R2_KEY_PREFIX, version, "audio", `music/maps/${levelId}-${locale}.json`);
  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "application/json",
    cacheControl: `public, max-age=${VERSIONED_CACHE_TTL}`,
  });
  return hit ?? forwardToContainer(c.env, c.req.raw, `audio:map:${levelId}:${locale}`);
});

// --- Video route (cross-version shared track, native R2 Range 206, Queue async warm on miss) ---
app.get("/vfs/Video/file/:file{.+}", async (c) => {
  const rawFile = c.req.param("file").replace(/\\/g, "/").replace(/^\/+/, "");
  const webmPath = rawFile.endsWith(".webm")
    ? rawFile
    : rawFile.endsWith(".usm")
      ? rawFile.replace(/\.usm$/i, ".webm")
      : `${rawFile}.webm`;

  const r2Key = buildSharedKey(c.env.R2_KEY_PREFIX, "video", webmPath);
  const fileName = webmPath.split("/").pop() || "video.webm";
  const rangeHeader = c.req.header("Range");

  const hit = await tryServeFromEdgeOrR2(c.req.raw, c.executionCtx, c.env, {
    r2Key,
    contentType: "video/webm",
    cacheControl: `public, max-age=${SHARED_MEDIA_CACHE_TTL}, immutable`,
    downloadFileName: fileName,
    inline: true,
    skipEdgeCache: true,
    rangeHeader,
  });

  if (hit) {
    return hit;
  }

  // Cold miss: enqueue background seekable WebM warm-up via Cloudflare Queues,
  // and immediately proxy live-streaming WebM from the Container.
  c.executionCtx.waitUntil(c.env.WARM_QUEUE.send({ type: "video_warm", file: rawFile }));
  return forwardToContainer(c.env, c.req.raw, `video:${webmPath}`);
});

// Fallback: proxy remaining routes (HEAD probes, BNK inspection, Video tree/search, OpenAPI) to Container
app.all("*", (c) => forwardToContainer(c.env, c.req.raw, "fallback"));

export default {
  fetch: app.fetch,
  async scheduled(_controller: ScheduledController, env: Env, ctx: ExecutionContext): Promise<void> {
    ctx.waitUntil(env.VERSION_WORKFLOW.create({ params: { force: false } }));
  },
  async queue(batch: MessageBatch<WarmQueueMessage>, env: Env): Promise<void> {
    await handleWarmQueue(batch, env);
  },
};
