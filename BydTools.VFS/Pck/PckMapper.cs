using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace BydTools.VFS.Pck;

/// <summary>
/// Resolves Wwise file IDs to human-readable paths
/// using an AudioDialog JSON file.
/// </summary>
public class PckMapper : Dictionary<string, string>
{
    private const ulong FnvOffset = 0xcbf29ce484222325;
    private const ulong FnvPrime = 0x100000001b3;
    private static readonly string[] KnownSoundTypes = ["voice", "music", "sfx"];

    /// <summary>
    /// Resolves a Wwise file ID to an output path.
    /// </summary>
    public bool TryGetMappedPath(string fileId, [NotNullWhen(true)] out string? path)
    {
        if (TryGetValue(fileId, out path))
            return true;
        if (!ulong.TryParse(fileId, out var id64))
            return false;

        var id32 = (uint)(id64 & 0xFFFFFFFF);
        return id32 != id64 && TryGetValue(id32.ToString(), out path);
    }

    public static uint ComputeFNV1HashForVoId(params ReadOnlySpan<string> inputs)
    {
        const uint prime = 0x01000193;
        const uint offsetBasis = 0x811C9DC5;

        uint hash = offsetBasis;
        unchecked
        {
            for (int i = 0; i < inputs.Length; i++)
            {
                if (i > 0)
                    hash = (hash * prime) ^ '/';

                string segment = inputs[i];
                if (string.IsNullOrEmpty(segment))
                    continue;

                foreach (char c in segment)
                {
                    uint ch = c;
                    if (ch - 'A' <= 'Z' - 'A')
                        ch += 0x20u;
                    else if (ch > 0x7F)
                        ch = char.ToLowerInvariant(c);
                    hash = (hash * prime) ^ ch;
                }
            }
        }

        return hash;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Fnv1A64Step(ulong hash, ReadOnlySpan<byte> data)
    {
        unchecked
        {
            foreach (byte b in data)
            {
                hash *= FnvPrime;
                hash ^= b;
            }
        }
        return hash;
    }

    private static ulong HashSegmentLowerUtf8(ulong hash, ReadOnlySpan<char> segment)
    {
        if (segment.IsEmpty)
            return hash;

        // Fast path: pure ASCII (99.9% of audio paths)
        bool isAscii = true;
        for (int i = 0; i < segment.Length; i++)
        {
            if (segment[i] > 0x7F)
            {
                isAscii = false;
                break;
            }
        }

        if (isAscii)
        {
            unchecked
            {
                for (int i = 0; i < segment.Length; i++)
                {
                    uint ch = segment[i];
                    if (ch - 'A' <= 'Z' - 'A')
                        ch += 0x20u;
                    hash *= FnvPrime;
                    hash ^= ch;
                }
            }
            return hash;
        }

        // Non-ASCII fallback: lowercase into stackalloc/pooled char buffer, then UTF-8 encode
        int maxUtf8 = Encoding.UTF8.GetMaxByteCount(segment.Length);
        char[]? rentedChars = segment.Length <= 256 ? null : ArrayPool<char>.Shared.Rent(segment.Length);
        byte[]? rentedBytes = maxUtf8 <= 512 ? null : ArrayPool<byte>.Shared.Rent(maxUtf8);
        try
        {
            Span<char> lowerChars = rentedChars is null
                ? stackalloc char[segment.Length]
                : rentedChars.AsSpan(0, segment.Length);
            segment.ToLowerInvariant(lowerChars);

            Span<byte> utf8Bytes = rentedBytes is null
                ? stackalloc byte[maxUtf8]
                : rentedBytes.AsSpan(0, maxUtf8);
            int written = Encoding.UTF8.GetBytes(lowerChars, utf8Bytes);
            return Fnv1A64Step(hash, utf8Bytes[..written]);
        }
        finally
        {
            if (rentedChars is not null)
                ArrayPool<char>.Shared.Return(rentedChars);
            if (rentedBytes is not null)
                ArrayPool<byte>.Shared.Return(rentedBytes);
        }
    }

    private static ulong GetAudioHash(params ReadOnlySpan<string> paths)
    {
        ulong hash = FnvOffset;
        for (int i = 0; i < paths.Length; i++)
        {
            if (i > 0)
            {
                hash = unchecked(hash * FnvPrime);
                hash ^= (byte)'/';
            }
            if (!string.IsNullOrEmpty(paths[i]))
            {
                hash = HashSegmentLowerUtf8(hash, paths[i].AsSpan());
            }
        }
        return hash;
    }

    public static IEnumerable<ulong> GetAudioHashes(string language, string? path, string? voId)
    {
        if (voId is { Length: > 0 })
        {
            yield return ComputeFNV1HashForVoId(voId);
            yield return GetAudioHash(voId);
        }

        if (path is { Length: > 0 })
        {
            yield return GetAudioHash(path);
            yield return ComputeFNV1HashForVoId(path);
        }

        foreach (var t in KnownSoundTypes)
        {
            if (path is { Length: > 0 })
            {
                yield return GetAudioHash(t, language, path);
                yield return GetAudioHash(t, path);
            }

            if (voId is { Length: > 0 })
            {
                yield return ComputeFNV1HashForVoId(t, voId);
                yield return ComputeFNV1HashForVoId(t, language, voId);
            }
        }
    }

    public static PckMapper ParseAudioDialog(IReadOnlyDictionary<string, JsonElement> root, string language)
    {
        var lang = language.ToLowerInvariant();
        var map = new PckMapper();

        foreach (var entry in root)
        {
            if (entry.Value.ValueKind != JsonValueKind.Object
                || !entry.Value.TryGetProperty("path", out var pathElement)
                || pathElement.GetString() is not { Length: > 0 } rawPath)
                continue;

            var normalizedPath = Path.DirectorySeparatorChar == '/'
                ? rawPath
                : rawPath.Replace('/', Path.DirectorySeparatorChar);

            foreach (var soundType in KnownSoundTypes)
            {
                var hashKey = GetAudioHash(soundType, lang, normalizedPath);

                var outputPath = Path.Combine(soundType, lang, normalizedPath);
                if (outputPath.EndsWith(".wem", StringComparison.OrdinalIgnoreCase))
                    outputPath = outputPath[..^4];

                map.TryAdd(outputPath, hashKey.ToString());
            }
        }

        return map;
    }
}
