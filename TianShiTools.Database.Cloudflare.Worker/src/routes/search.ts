import type { Env } from "../types";
import { VERSIONED_CACHE_TTL } from "../utils/cache";

export const D1_INDEXED_VERSION_KV_KEY = "d1_indexed_version";

interface SearchResultItem {
  table: string;
  path: string;
  id: number;
}

const REGEX_META_RE = /[.*+?^${}()|[\]\\]/;

// Isolate-local 30s memoization of whether D1 is ready for a given version
let cachedD1Version: { value: string; expiresAt: number } | null = null;

async function isD1ReadyForVersion(env: Env, version: string): Promise<boolean> {
  const now = Date.now();
  if (cachedD1Version && cachedD1Version.expiresAt > now) {
    return cachedD1Version.value === version;
  }

  const kvVer = await env.META_KV.get(D1_INDEXED_VERSION_KV_KEY);
  if (kvVer) {
    cachedD1Version = { value: kvVer, expiresAt: now + 30_000 };
    return kvVer === version;
  }

  return false;
}

function escapeFtsPhrase(literal: string): string {
  return `"${literal.replace(/"/g, '""')}"`;
}

function escapeLike(literal: string): string {
  return `%${literal.replace(/[\\%_]/g, "\\$&")}%`;
}

/**
 * Extracts the longest plain literal substring from a regex pattern to use as a D1 pre-filter.
 * Returns empty string if the pattern has alternation at top-level or no usable literal anchor.
 */
function extractLongestLiteralAnchor(pattern: string): string {
  if (pattern.includes("|")) return "";
  // Strip escaped sequences, character classes [...], and quantifiers {...} before extracting literal runs
  const cleaned = pattern
    .replace(/\\./g, "\0")
    .replace(/\[[^\]]*\]/g, "\0")
    .replace(/\{[^}]*\}/g, "\0");
  const segments = cleaned.split(/[.*+?^$()|[\]\\]/);
  let best = "";
  for (const seg of segments) {
    if (!seg.includes("\0") && seg.length > best.length) {
      best = seg;
    }
  }
  return best;
}

/**
 * Executes `/i18n/search/{searchTables}/{criteria}` strictly at the Cloudflare Edge using D1 FTS5 (trigram).
 * Never falls back to the .NET Container:
 * - Unanchored/complex regex returns HTTP 400 "too complex".
 * - Uninitialized D1 index returns HTTP 503.
 */
export async function handleEdgeI18nSearch(
  env: Env,
  ctx: Pick<ExecutionContext, "waitUntil">,
  version: string,
  normalizedTables: string,
  criteria: string,
  r2CacheKey: string
): Promise<Response> {
  if (!criteria.trim()) {
    return new Response("[]", {
      status: 200,
      headers: {
        "Content-Type": "application/json",
        "Cache-Control": `public, max-age=${VERSIONED_CACHE_TTL}`,
      },
    });
  }

  let regex: RegExp;
  try {
    regex = new RegExp(criteria, "i");
  } catch {
    return new Response("Invalid regular expression pattern.", { status: 400 });
  }

  const isRegex = REGEX_META_RE.test(criteria);
  const anchor = isRegex ? extractLongestLiteralAnchor(criteria) : "";
  if (isRegex && !anchor) {
    return new Response("too complex", { status: 400 });
  }

  if (!(await isD1ReadyForVersion(env, version))) {
    return new Response("Search index is initializing, please retry later.", {
      status: 503,
      headers: { "Retry-After": "30" },
    });
  }

  const matchedIdSet = new Set<number>();

  if (!isRegex) {
    if (criteria.length >= 3) {
      const { results } = await env.SEARCH_DB.prepare(
        "SELECT DISTINCT id FROM i18n_fts WHERE version = ?1 AND i18n_fts MATCH ?2 LIMIT 1000"
      )
        .bind(version, escapeFtsPhrase(criteria))
        .all<{ id: number }>();
      for (const row of results) matchedIdSet.add(row.id);
    } else {
      const { results } = await env.SEARCH_DB.prepare(
        "SELECT DISTINCT id FROM i18n_texts WHERE version = ?1 AND text LIKE ?2 ESCAPE '\\' LIMIT 1000"
      )
        .bind(version, escapeLike(criteria))
        .all<{ id: number }>();
      for (const row of results) matchedIdSet.add(row.id);
    }
  } else {
    const query =
      anchor.length >= 3
        ? env.SEARCH_DB.prepare(
            "SELECT id, text FROM i18n_fts WHERE version = ?1 AND i18n_fts MATCH ?2 LIMIT 5000"
          ).bind(version, escapeFtsPhrase(anchor))
        : env.SEARCH_DB.prepare(
            "SELECT id, text FROM i18n_texts WHERE version = ?1 AND text LIKE ?2 ESCAPE '\\' LIMIT 5000"
          ).bind(version, escapeLike(anchor));

    const { results } = await query.all<{ id: number; text: string }>();
    for (const row of results) {
      if (regex.test(row.text)) {
        matchedIdSet.add(row.id);
      }
    }
  }

  const matchedIds = Array.from(matchedIdSet);
  const items: SearchResultItem[] = [];

  if (matchedIds.length > 0) {
    const tableFilter =
      normalizedTables === "all" ? null : normalizedTables.split(",").filter(Boolean);

    // Keep bound parameters safely below D1's 100-parameter limit
    const maxIdsPerBatch = tableFilter ? Math.max(10, 90 - tableFilter.length) : 85;

    for (let i = 0; i < matchedIds.length; i += maxIdsPerBatch) {
      const idChunk = matchedIds.slice(i, i + maxIdsPerBatch);
      const idPlaceholders = idChunk.map(() => "?").join(",");

      if (tableFilter && tableFilter.length > 0) {
        const tblPlaceholders = tableFilter.map(() => "?").join(",");
        const sql = `SELECT table_name, json_path, id FROM table_refs WHERE version = ? AND table_name IN (${tblPlaceholders}) AND id IN (${idPlaceholders})`;
        const { results } = await env.SEARCH_DB.prepare(sql)
          .bind(version, ...tableFilter, ...idChunk)
          .all<{ table_name: string; json_path: string; id: number }>();

        for (const r of results) {
          items.push({ table: r.table_name, path: r.json_path, id: r.id });
        }
      } else {
        const sql = `SELECT table_name, json_path, id FROM table_refs WHERE version = ? AND id IN (${idPlaceholders})`;
        const { results } = await env.SEARCH_DB.prepare(sql)
          .bind(version, ...idChunk)
          .all<{ table_name: string; json_path: string; id: number }>();

        for (const r of results) {
          items.push({ table: r.table_name, path: r.json_path, id: r.id });
        }
      }
    }
  }

  const jsonBody = JSON.stringify(items);
  const headers = new Headers({
    "Content-Type": "application/json",
    "Cache-Control": `public, max-age=${VERSIONED_CACHE_TTL}`,
    "X-Search-Engine": "cloudflare-d1-fts5",
  });
  const response = new Response(jsonBody, { status: 200, headers });

  // Persist result in R2 + Edge Cache asynchronously so repeat queries don't even touch D1
  const edgeCacheKey = new Request(`https://r2-cache.internal/${r2CacheKey}`, { method: "GET" });
  ctx.waitUntil(
    Promise.all([
      env.R2_BUCKET.put(r2CacheKey, jsonBody, { httpMetadata: { contentType: "application/json" } }),
      caches.default.put(edgeCacheKey, response.clone()),
    ])
  );

  return response;
}
