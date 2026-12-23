import type { Env } from "../types";

const NETWORK_CONFIG_URL =
  "https://game-config.hypergryph.com/api/remote_config/v2/3/prod-obt/default/default/network_config";
const GAME_CONFIG_URL =
  "https://game-config.hypergryph.com/api/remote_config/v2/3/prod-obt/default/Windows/game_config";
const RC_KEY_CN_B64 = "Wgxugl5qVirx7r3km6nXtA==";

let cachedAesKey: CryptoKey | null = null;

function base64ToBytes(b64: string): Uint8Array {
  const bin = atob(b64.trim());
  const bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) {
    bytes[i] = bin.charCodeAt(i);
  }
  return bytes;
}

async function getRcAesKey(): Promise<CryptoKey> {
  if (cachedAesKey) return cachedAesKey;
  const rawKey = base64ToBytes(RC_KEY_CN_B64);
  cachedAesKey = await crypto.subtle.importKey("raw", rawKey, { name: "AES-CBC" }, false, ["decrypt"]);
  return cachedAesKey;
}

async function fetchAndDecryptRcConfig(
  url: string,
  cacheKeyUrl: string,
  ctx: Pick<ExecutionContext, "waitUntil">
): Promise<Response> {
  const edgeCache = caches.default;
  const cacheReq = new Request(cacheKeyUrl, { method: "GET" });
  const hit = await edgeCache.match(cacheReq);
  if (hit) return hit;

  const upstream = await fetch(url);
  if (!upstream.ok) {
    return new Response(`Upstream config fetch failed: ${upstream.status}`, { status: 502 });
  }

  const rawText = await upstream.text();
  const decoded = base64ToBytes(rawText);
  if (decoded.length < 16) {
    return new Response("Invalid remote config payload", { status: 502 });
  }

  const iv = decoded.slice(0, 16);
  const cipher = decoded.slice(16);
  const key = await getRcAesKey();
  const plainBuf = await crypto.subtle.decrypt({ name: "AES-CBC", iv }, key, cipher);

  const response = new Response(plainBuf, {
    status: 200,
    headers: {
      "Content-Type": "application/json; charset=utf-8",
      "Cache-Control": "public, max-age=60",
    },
  });

  ctx.waitUntil(edgeCache.put(cacheReq, response.clone()));
  return response;
}

export function handleNetworkConfig(_env: Env, ctx: Pick<ExecutionContext, "waitUntil">): Promise<Response> {
  return fetchAndDecryptRcConfig(NETWORK_CONFIG_URL, "https://rc-cache.internal/network-config", ctx);
}

export function handleGameConfig(_env: Env, ctx: Pick<ExecutionContext, "waitUntil">): Promise<Response> {
  return fetchAndDecryptRcConfig(GAME_CONFIG_URL, "https://rc-cache.internal/game-config", ctx);
}
