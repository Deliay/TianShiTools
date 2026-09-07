using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace BydTools.VFS.Pck;

/// <summary>
/// Resolves Wwise file IDs to human-readable paths
/// using an AudioDialog JSON file.
/// <para>
/// Expected format: <c>{ "id": { "path": "v1d0/.../file.wem", ... }, ... }</c>
/// </para>
/// <para>
/// PCK file IDs are FNV-1a 64-bit hashes of <c>{soundType}/{language}/{path}</c> (lowercased).
/// This mapper internally tries known prefixes <c>voice</c>, <c>music</c>, and <c>sfx</c>
/// for each AudioDialog row and records all resulting hashes as lookup keys.
/// </para>
/// </summary>
public class PckMapper : Dictionary<string, string>
{
    private const ulong FnvOffset = 0xcbf29ce484222325;
    private const ulong FnvPrime = 0x100000001b3;
    private static readonly string[] KnownSoundTypes = ["voice", "music", "sfx"];

    /// <summary>
    /// Resolves a Wwise file ID to an output path.
    /// Returns <c>null</c> if the ID has no mapping.
    /// </summary>
    public bool TryGetMappedPath(string fileId, [NotNullWhen(true)]out string? path)
    {
        if (TryGetValue(fileId, out path)) return true;
        if (!ulong.TryParse(fileId, out var id64)) return false;

        var id32 = (uint)(id64 & 0xFFFFFFFF);
        return id32 != id64 && TryGetValue(id32.ToString(), out path);
    }

    public static uint ComputeFNV1HashForVoId(params string[] inputs) 
    { 
        var input = string.Join('/', inputs).ToLower();
        
        const uint prime = 0x01000193; 
        const uint offsetBasis = 0x811C9DC5; 
   
        uint hash = offsetBasis; 
   
        foreach (char c in input) 
        { 
            uint ch = c; 
            if (ch - 'A' <= 'Z' - 'A') 
                ch += 0x20u; 
            hash = (hash * prime) ^ ch; 
        } 
   
        return hash; 
    }
    

    private static ulong Fnv1A64(ReadOnlySpan<byte> data)
    {
        var hash = FnvOffset;
        foreach (var b in data)
        {
            hash = unchecked(hash * FnvPrime);
            hash ^= b;
        }
        return hash;
    }

    private static ulong GetHash(string input)
    {
        var hashInput = input.ToLowerInvariant();
        var hash = Fnv1A64(Encoding.UTF8.GetBytes(hashInput));
        return hash;
    }

    private static ulong GetAudioHash(params string[] paths)
    {
        return GetHash(string.Join('/', paths));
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
                || pathElement.GetString() is not { Length: > 0 } rawPath) continue;

            var normalizedPath = Path.Join(rawPath.Split('/'));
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
