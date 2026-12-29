using System.Collections.Frozen;
using System.Net.Http.Headers;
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
    private const int SingleFileMaxBufferSize = 32 * 1024 * 1024; // Cap per-stream buffer for single-file reads

    private static readonly AsyncLocal<int> IndexChunkCacheScopeDepth = new();

    /// <summary>
    /// Returns <see langword="true"/> when the current async flow is inside an indexing scope
    /// (startup PCK indexing, manifest loading, map BGM indexing) that uses 256 MiB aligned S3 <c>.chk</c> chunk caching.
    /// Outside this scope, single-file extraction downloads only the exact file slice without caching <c>.chk</c> chunks.
    /// </summary>
    public static bool IsIndexChunkCacheActive => IndexChunkCacheScopeDepth.Value > 0;

    /// <summary>
    /// Enables 256 MiB aligned <c>.chk</c> S3 chunk caching for the current async execution flow.
    /// </summary>
    public static IDisposable BeginIndexChunkCacheScope()
    {
        var previous = IndexChunkCacheScopeDepth.Value;
        IndexChunkCacheScopeDepth.Value = previous + 1;
        return new IndexChunkCacheScope(previous);
    }

    private sealed class IndexChunkCacheScope(int previousDepth) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                IndexChunkCacheScopeDepth.Value = previousDepth;
            }
        }
    }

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
        var useChunkCache = IsIndexChunkCacheActive
            && fileName.EndsWith(".chk", StringComparison.OrdinalIgnoreCase);
        var cacheFileKey = useChunkCache ? $"{blockHash}/{fileName}" : null;
        var bufferSize = useChunkCache
            ? HttpRangeStream.DefaultBufferSize
            : (entry.Size is > 0 and <= SingleFileMaxBufferSize ? (int)entry.Size : HttpRangeStream.DefaultBufferSize);

        return new HttpRangeStream(
            CreateClient(),
            entry.Url,
            baseOffset: 0,
            length: entry.Size > 0 ? entry.Size : -1,
            bufferSize: bufferSize,
            s3Cache: useChunkCache ? _s3Cache : null,
            cacheVersion: useChunkCache ? _version : null,
            cacheFileKey: cacheFileKey,
            remoteFileLength: entry.Size > 0 ? entry.Size : -1);
    }

    public Stream? TryOpenReadSlice(string blockHash, string fileName, long offset, long length)
    {
        if (!_blocks.TryGetValue(blockHash, out var fileMap) || !fileMap.TryGetValue(fileName, out var entry))
            return null;

        if (offset < 0 || length < 0)
            return null;

        var useChunkCache = IsIndexChunkCacheActive
            && fileName.EndsWith(".chk", StringComparison.OrdinalIgnoreCase);
        var cacheFileKey = useChunkCache ? $"{blockHash}/{fileName}" : null;
        var bufferSize = useChunkCache
            ? HttpRangeStream.DefaultBufferSize
            : (length is > 0 and <= SingleFileMaxBufferSize ? (int)length : HttpRangeStream.DefaultBufferSize);

        return new HttpRangeStream(
            CreateClient(),
            entry.Url,
            baseOffset: offset,
            length: length,
            bufferSize: bufferSize,
            s3Cache: useChunkCache ? _s3Cache : null,
            cacheVersion: useChunkCache ? _version : null,
            cacheFileKey: cacheFileKey,
            remoteFileLength: entry.Size > 0 ? entry.Size : -1);
    }

    public async Task<Stream?> TryOpenSequentialSliceAsync(
        string blockHash,
        string fileName,
        long offset,
        long length,
        CancellationToken cancellationToken = default)
    {
        if (!_blocks.TryGetValue(blockHash, out var fileMap) || !fileMap.TryGetValue(fileName, out var entry))
            return null;

        if (offset < 0 || length < 0)
            return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, entry.Url);
        if (offset > 0 || (entry.Size > 0 && offset + length < entry.Size))
        {
            request.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);
        }

        var response = await CreateClient()
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        try
        {
            response.EnsureSuccessStatusCode();
            var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return new HttpResponseOwnedStream(response, contentStream);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private sealed class HttpResponseOwnedStream(HttpResponseMessage response, Stream inner) : Stream
    {
        private bool _disposed;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => inner.Read(buffer);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => inner.ReadAsync(buffer, cancellationToken);
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            => inner.CopyToAsync(destination, bufferSize, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (disposing)
                {
                    inner.Dispose();
                    response.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                await inner.DisposeAsync().ConfigureAwait(false);
                response.Dispose();
            }
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
