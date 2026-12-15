using System.Collections.Frozen;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Direct.Api.Cache;

namespace TianShiTools.Database.Direct.Api.Cdn;

public readonly record struct CdnVfsFileEntry(string Url, long Size, string Md5);

/// <summary>
/// CDN-backed implementation of <see cref="IVfsFileSource"/> that maps VFS block hashes
/// and <c>.blc</c>/<c>.chk</c> file names directly to remote CDN URLs without writing to local disk.
/// </summary>
public sealed class CdnVfsFileSource : IVfsFileSource
{
    public const string HttpClientName = "CdnVfs";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _version;
    private readonly S3CacheService? _s3Cache;
    private readonly FrozenDictionary<string, FrozenDictionary<string, CdnVfsFileEntry>> _blocks;
    private readonly string[] _blockHashes;

    public CdnVfsFileSource(
        IHttpClientFactory httpClientFactory,
        string version,
        string sourceName,
        FrozenDictionary<string, FrozenDictionary<string, CdnVfsFileEntry>> blocks,
        string[] blockHashes,
        S3CacheService? s3Cache = null)
    {
        _httpClientFactory = httpClientFactory;
        _version = version;
        _s3Cache = s3Cache;
        SourceName = sourceName;
        _blocks = blocks;
        _blockHashes = blockHashes;
    }

    public string SourceName { get; }

    public IReadOnlyList<string> GetBlockHashes() => _blockHashes;

    public static CdnVfsFileSource FromIndexes(
        IHttpClientFactory httpClientFactory,
        string version,
        IReadOnlyList<(EndfieldLatestResource Resource, VfsIndex Index)> indexes,
        S3CacheService? s3Cache = null)
    {
        var blocks = new Dictionary<string, Dictionary<string, CdnVfsFileEntry>>(StringComparer.OrdinalIgnoreCase);

        // Apply initial manifests first, then subsequent/hotfix manifests so newer resources
        // override initial ones (matching Persistent > StreamingAssets precedence).
        var ordered = indexes
            .OrderByDescending(static item => item.Index.isInitial || string.Equals(item.Resource.name, "initial", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (var (resource, index) in ordered)
        {
            var baseUrl = resource.path.TrimEnd('/');
            foreach (var file in index.files)
            {
                if (!TryParseVfsPath(file.name, out var blockHash, out var fileName))
                    continue;

                var relativePath = file.name.Replace('\\', '/').TrimStart('/');
                var url = $"{baseUrl}/{relativePath}";

                if (!blocks.TryGetValue(blockHash, out var fileMap))
                {
                    fileMap = new Dictionary<string, CdnVfsFileEntry>(StringComparer.OrdinalIgnoreCase);
                    blocks[blockHash] = fileMap;
                }

                fileMap[fileName] = new CdnVfsFileEntry(url, file.size, file.md5);
            }
        }

        var frozenBlocks = blocks.ToFrozenDictionary(
            static kv => kv.Key,
            static kv => kv.Value.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

        var blockHashes = blocks
            .Where(static kv => kv.Value.ContainsKey($"{kv.Key}.blc"))
            .Select(static kv => kv.Key)
            .OrderBy(static h => h, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new CdnVfsFileSource(httpClientFactory, version, $"cdn:{version}", frozenBlocks, blockHashes, s3Cache);
    }

    private static bool TryParseVfsPath(string rawName, out string blockHash, out string fileName)
    {
        blockHash = string.Empty;
        fileName = string.Empty;

        if (string.IsNullOrWhiteSpace(rawName))
            return false;

        var normalized = rawName.Replace('\\', '/').TrimStart('/');
        if (!normalized.StartsWith("VFS/", StringComparison.OrdinalIgnoreCase))
            return false;

        var rest = normalized.AsSpan(4);
        var slashIndex = rest.IndexOf('/');
        if (slashIndex <= 0 || slashIndex >= rest.Length - 1)
            return false;

        blockHash = rest[..slashIndex].ToString();
        fileName = rest[(slashIndex + 1)..].ToString();
        return true;
    }

    private HttpClient CreateClient() => _httpClientFactory.CreateClient(HttpClientName);

    private CdnVfsFileEntry ResolveEntry(string blockHash, string fileName)
    {
        if (_blocks.TryGetValue(blockHash, out var fileMap) && fileMap.TryGetValue(fileName, out var entry))
            return entry;

        throw new FileNotFoundException($"CDN VFS file not found: VFS/{blockHash}/{fileName}");
    }

    public byte[] ReadAllBytes(string blockHash, string fileName)
    {
        var entry = ResolveEntry(blockHash, fileName);
        using var request = new HttpRequestMessage(HttpMethod.Get, entry.Url);
        using var response = CreateClient().Send(request, HttpCompletionOption.ResponseContentRead);
        response.EnsureSuccessStatusCode();
        using var stream = response.Content.ReadAsStream();
        using var ms = entry.Size > 0 ? new MemoryStream((int)entry.Size) : new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ReadAllBytesAsync(string blockHash, string fileName, CancellationToken cancellationToken = default)
    {
        var entry = ResolveEntry(blockHash, fileName);

        if (_s3Cache is { IsEnabled: true }
            && !string.IsNullOrEmpty(_version)
            && fileName.EndsWith(".blc", StringComparison.OrdinalIgnoreCase))
        {
            var cached = await _s3Cache.GetOrCreateBytesAsync(
                _version,
                category: "vfs/blc",
                key: $"{blockHash}/{fileName}",
                contentType: "application/octet-stream",
                factory: async ct => await CreateClient().GetByteArrayAsync(entry.Url, ct).ConfigureAwait(false),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (cached is not null)
                return cached;
        }

        return await CreateClient().GetByteArrayAsync(entry.Url, cancellationToken).ConfigureAwait(false);
    }

    public Stream OpenReadStream(string blockHash, string fileName)
    {
        var entry = ResolveEntry(blockHash, fileName);
        var cacheFileKey = fileName.EndsWith(".chk", StringComparison.OrdinalIgnoreCase)
            ? $"{blockHash}/{fileName}"
            : null;
        return new HttpRangeStream(
            CreateClient(),
            entry.Url,
            baseOffset: 0,
            length: entry.Size > 0 ? entry.Size : -1,
            s3Cache: cacheFileKey is not null ? _s3Cache : null,
            cacheVersion: cacheFileKey is not null ? _version : null,
            cacheFileKey: cacheFileKey);
    }

    public Stream? TryOpenReadSlice(string blockHash, string fileName, long offset, long length)
    {
        if (!_blocks.TryGetValue(blockHash, out var fileMap) || !fileMap.TryGetValue(fileName, out var entry))
            return null;

        if (offset < 0 || length < 0)
            return null;

        var cacheFileKey = fileName.EndsWith(".chk", StringComparison.OrdinalIgnoreCase)
            ? $"{blockHash}/{fileName}"
            : null;
        return new HttpRangeStream(
            CreateClient(),
            entry.Url,
            baseOffset: offset,
            length: length,
            s3Cache: cacheFileKey is not null ? _s3Cache : null,
            cacheVersion: cacheFileKey is not null ? _version : null,
            cacheFileKey: cacheFileKey);
    }
}
