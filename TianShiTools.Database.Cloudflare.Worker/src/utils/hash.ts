const textEncoder = new TextEncoder();

/**
 * FNV-1a 32-bit hash over UTF-8 bytes.
 * Matches C# <c>ShardHash.Fnv1a32</c> byte-for-byte.
 */
export function fnv1a32(input: string): number {
  const bytes = textEncoder.encode(input);
  let hash = 0x811c9dc5;
  for (let i = 0; i < bytes.length; i++) {
    hash ^= bytes[i];
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  return hash >>> 0;
}

export function computeShardId(key: string, shardCount: number): string {
  const count = Math.max(1, shardCount);
  return (fnv1a32(key) % count).toString(16).padStart(2, "0");
}

export function normalizeFolder(folder?: string): string {
  if (!folder) return "";
  return folder.replace(/\\/g, "/").replace(/^\/+|\/+$/g, "");
}

/**
 * Computes 16-char lowercase SHA-256 hex key for a normalized folder path.
 * Matches C# <c>ShardHash.ComputeFolderKey</c> byte-for-byte.
 */
export async function computeFolderKey(folder?: string): Promise<string> {
  const normalized = normalizeFolder(folder);
  const digest = await crypto.subtle.digest("SHA-256", textEncoder.encode(normalized));
  const bytes = new Uint8Array(digest, 0, 8);
  let hex = "";
  for (let i = 0; i < bytes.length; i++) {
    hex += bytes[i].toString(16).padStart(2, "0");
  }
  return hex;
}

export async function sha256Hex(input: string): Promise<string> {
  const digest = await crypto.subtle.digest("SHA-256", textEncoder.encode(input));
  const bytes = new Uint8Array(digest);
  let hex = "";
  for (let i = 0; i < bytes.length; i++) {
    hex += bytes[i].toString(16).padStart(2, "0");
  }
  return hex;
}
