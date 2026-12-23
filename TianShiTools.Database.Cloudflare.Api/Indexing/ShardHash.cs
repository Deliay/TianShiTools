using System.Security.Cryptography;
using System.Text;

namespace TianShiTools.Database.Cloudflare.Api.Indexing;

/// <summary>
/// Deterministic, cross-runtime (C# &amp; TypeScript Worker) shard hash utilities.
/// Uses FNV-1a 32-bit over UTF-8 bytes for fixed-bucket sharding and SHA-256 hex prefix for folder paths.
/// </summary>
public static class ShardHash
{
    public static uint Fnv1a32(string value)
    {
        var byteCount = Encoding.UTF8.GetByteCount(value);
        Span<byte> stackBuf = byteCount <= 256 ? stackalloc byte[byteCount] : default;
        byte[]? rented = byteCount > 256 ? System.Buffers.ArrayPool<byte>.Shared.Rent(byteCount) : null;
        try
        {
            var span = rented is not null ? rented.AsSpan(0, byteCount) : stackBuf;
            Encoding.UTF8.GetBytes(value, span);

            uint hash = 2166136261u;
            for (var i = 0; i < span.Length; i++)
            {
                hash ^= span[i];
                hash *= 16777619u;
            }

            return hash;
        }
        finally
        {
            if (rented is not null)
                System.Buffers.ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public static string ComputeShardId(string key, int shardCount)
    {
        var count = (uint)Math.Max(1, shardCount);
        return (Fnv1a32(key) % count).ToString("x2");
    }

    public static string ComputeShardId(ulong key, int shardCount)
    {
        var count = (ulong)Math.Max(1, shardCount);
        return ((uint)(key % count)).ToString("x2");
    }

    public static string NormalizeFolder(string? folder)
        => string.IsNullOrWhiteSpace(folder)
            ? string.Empty
            : folder.Replace('\\', '/').Trim('/');

    /// <summary>
    /// Computes a collision-resistant 16-char lowercase hex key for a normalized folder path.
    /// Identical to Worker's <c>sha256Hex(normalizedFolder).slice(0, 16)</c>.
    /// </summary>
    public static string ComputeFolderKey(string? folder)
    {
        var normalized = NormalizeFolder(folder);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(normalized), hash);
        return Convert.ToHexStringLower(hash[..8]);
    }
}
