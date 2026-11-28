using TianShiTools.AssetBundle.Unity.Endfield;

namespace TianShiTools.AssetBundle.Unity;

/// <summary>
/// On-demand, queryable read-only container for Endfield aggregate bundles and standalone Unity SerializedFiles.
/// Storage blocks and resource streams (.resS) are decoded lazily only when accessed.
/// </summary>
public sealed class UnityBundle : IDisposable
{
    private readonly EndfieldBundleFile? _endfieldBundle;
    private readonly Dictionary<string, EndfieldBundleNode>? _nodesByFileName;
    private readonly byte[]? _standaloneData;
    private readonly string _standaloneName;

    private readonly List<IDisposable> _ownedResources = [];
    private List<SerializedFile>? _cachedSerializedFiles;
    private bool _disposed;

    private UnityBundle(EndfieldBundleFile endfieldBundle)
    {
        _endfieldBundle = endfieldBundle;
        _standaloneName = string.Empty;
        _nodesByFileName = new Dictionary<string, EndfieldBundleNode>(endfieldBundle.Nodes.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var node in endfieldBundle.Nodes)
        {
            _nodesByFileName.TryAdd(Path.GetFileName(node.Path), node);
        }
    }

    private UnityBundle(byte[] standaloneData, string fileName)
    {
        _standaloneData = standaloneData;
        _standaloneName = fileName;
    }

    public static UnityBundle Open(Stream stream, string fileName = "")
    {
        var data = ReadAllBytes(stream);
        return Open(data, fileName);
    }

    public static async Task<UnityBundle> OpenAsync(Stream stream, string fileName = "", CancellationToken cancellationToken = default)
    {
        var data = await ReadAllBytesAsync(stream, cancellationToken).ConfigureAwait(false);
        return Open(data, fileName);
    }

    public static UnityBundle Open(byte[] data, string fileName = "")
    {
        if (EndfieldBundleFile.IsEndfieldBundle(data))
        {
            return new UnityBundle(EndfieldBundleFile.Parse(data));
        }

        return new UnityBundle(data, fileName);
    }

    public Stream? OpenResourceStream(string resourcePath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_endfieldBundle is null || _nodesByFileName is null)
            return null;

        var lookup = _nodesByFileName.GetAlternateLookup<ReadOnlySpan<char>>();
        var fileName = Path.GetFileName(resourcePath.AsSpan());
        return lookup.TryGetValue(fileName, out var node)
            ? _endfieldBundle.OpenNodeStream(node)
            : null;
    }

    public IEnumerable<SerializedFile> EnumerateSerializedFiles()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_cachedSerializedFiles is not null)
        {
            foreach (var sf in _cachedSerializedFiles)
                yield return sf;
            yield break;
        }

        var parsed = new List<SerializedFile>();

        if (_endfieldBundle is not null)
        {
            foreach (var node in _endfieldBundle.Nodes)
            {
                if (IsKnownNonSerializedFile(node.Path))
                    continue;

                var nodeStream = _endfieldBundle.OpenNodeStream(node);
                var reader = new EndianBinaryReader(nodeStream, isBigEndian: true, leaveOpen: false);
                if (!SerializedFile.LooksLikeSerializedFile(reader, node.Path))
                {
                    reader.Dispose();
                    continue;
                }

                _ownedResources.Add(reader);
                var sf = new SerializedFile(reader, node.Path);
                parsed.Add(sf);
                yield return sf;
            }
        }
        else if (_standaloneData is not null)
        {
            var reader = new EndianBinaryReader(_standaloneData, isBigEndian: true);
            if (SerializedFile.LooksLikeSerializedFile(reader, _standaloneName))
            {
                _ownedResources.Add(reader);
                var sf = new SerializedFile(reader, _standaloneName);
                parsed.Add(sf);
                yield return sf;
            }
            else
            {
                reader.Dispose();
            }
        }

        _cachedSerializedFiles = parsed;
    }

    public IEnumerable<Texture2D> EnumerateTextures()
    {
        foreach (var sf in EnumerateSerializedFiles())
        {
            foreach (var obj in sf.Objects)
            {
                if (obj.ClassId != (int)ClassIDType.Texture2D)
                    continue;

                yield return new Texture2D(sf, obj);
            }
        }
    }

    public Texture2D? FindTexture(string name, StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        foreach (var sf in EnumerateSerializedFiles())
        {
            foreach (var obj in sf.Objects)
            {
                if (obj.ClassId != (int)ClassIDType.Texture2D)
                    continue;

                var peekedName = Texture2D.PeekName(sf, obj);
                if (string.Equals(peekedName, name, comparison))
                    return new Texture2D(sf, obj);
            }
        }

        return null;
    }

    public Texture2D? FindTexture(Predicate<Texture2D> predicate)
    {
        foreach (var texture in EnumerateTextures())
        {
            if (predicate(texture))
                return texture;
        }

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        foreach (var resource in _ownedResources)
        {
            resource.Dispose();
        }

        _ownedResources.Clear();
    }

    private static bool IsKnownNonSerializedFile(string path) =>
        path.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".resource", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".config", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".dat", StringComparison.OrdinalIgnoreCase);

    private static byte[] ReadAllBytes(Stream stream)
    {
        if (stream is MemoryStream ms && ms.Position == 0 && ms.TryGetBuffer(out var seg) &&
            seg.Offset == 0 && seg.Count == seg.Array!.Length)
        {
            return seg.Array;
        }

        if (stream.CanSeek)
        {
            var remaining = stream.Length - stream.Position;
            if (remaining is >= 0 and <= int.MaxValue)
            {
                var buffer = new byte[(int)remaining];
                stream.ReadExactly(buffer);
                return buffer;
            }
        }

        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream ms && ms.Position == 0 && ms.TryGetBuffer(out var seg) &&
            seg.Offset == 0 && seg.Count == seg.Array!.Length)
        {
            return seg.Array;
        }

        if (stream.CanSeek)
        {
            var remaining = stream.Length - stream.Position;
            if (remaining is >= 0 and <= int.MaxValue)
            {
                var buffer = new byte[(int)remaining];
                await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
                return buffer;
            }
        }

        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
        return copy.ToArray();
    }
}
