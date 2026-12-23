using System.Collections.Frozen;
using System.Net.Http.Headers;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Common.Endfield.GameVersion;

namespace TianShiTools.Database.Cloudflare.Api.Cdn;

public readonly record struct CdnVfsFileEntry(string Url, long Size, string Md5);

/// <summary>
/// CDN-backed <see cref="IVfsFileSource"/> tailored for Cloudflare Containers:
/// - Caches <c>.blc</c> manifests in R2 under <c>v/{version}/vfs/blc/</c>.
/// - Streams large <c>.chk</c> files directly to container <c>/tmp</c> disk during preloading
///   instead of allocating giant <c>byte[]</c> arrays on the managed heap.
/// </summary>
public sealed class CloudflareCdnVfsFileSource : IVfsFileSource
{
    public const string HttpClientName = "CloudflareCdnVfs";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _version;
    private readonly R2StorageService? _r2;
    private readonly FrozenDictionary<string, FrozenDictionary<string, CdnVfsFileEntry>> _blocks;
    private readonly string[] _blockHashes;

    public CloudflareCdnVfsFileSource(
        IHttpClientFactory httpClientFactory,
        string version,
        string sourceName,
        FrozenDictionary<string, FrozenDictionary<string, CdnVfsFileEntry>> blocks,
        string[] blockHashes,
        R2StorageService? r2 = null)
    {
        _httpClientFactory = httpClientFactory;
        _version = version;
        _r2 = r2;
        SourceName = sourceName;
        _blocks = blocks;
        _blockHashes = blockHashes;
    }

    public string SourceName { get; }
    public IReadOnlyList<string> GetBlockHashes() => _blockHashes;

    public static CloudflareCdnVfsFileSource FromIndexes(
        IHttpClientFactory httpClientFactory,
        string version,
        IReadOnlyList<(EndfieldLatestResource Resource, VfsIndex Index)> indexes,
        R2StorageService? r2 = null)
    {
        var blocks = new Dictionary<string, Dictionary<string, CdnVfsFileEntry>>(StringComparer.OrdinalIgnoreCase);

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

        return new CloudflareCdnVfsFileSource(httpClientFactory, version, $"cf-cdn:{version}", frozenBlocks, blockHashes, r2);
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

    /// <summary>
    /// Streams a remote VFS file (such as a Table <c>.chk</c> chunk) directly to a temporary file on disk
    /// with constant 64 KiB buffer overhead instead of allocating the full chunk in RAM.
    /// </summary>
    public async Task<string> DownloadToTempFileAsync(
        string blockHash,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var entry = ResolveEntry(blockHash, fileName);
        var tempPath = Path.Combine(Path.GetTempPath(), $"tianshi-chk-{Guid.NewGuid():N}.chk");

        using var request = new HttpRequestMessage(HttpMethod.Get, entry.Url);
        using var response = await CreateClient()
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        try
        {
            await using var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            await using var fs = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                options: FileOptions.Asynchronous | FileOptions.SequentialScan);
            await remoteStream.CopyToAsync(fs, 64 * 1024, cancellationToken).ConfigureAwait(false);
            return tempPath;
        }
        catch
        {
            try { File.Delete(tempPath); } catch { /* ignore */ }
            throw;
        }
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

        if (_r2 is { IsEnabled: true }
            && !string.IsNullOrEmpty(_version)
            && fileName.EndsWith(".blc", StringComparison.OrdinalIgnoreCase))
        {
            var key = _r2.BuildVersionedKey(_version, "vfs/blc", $"{blockHash}/{fileName}");
            var cached = await _r2.GetOrCreateBytesAsync(
                key,
                "application/octet-stream",
                async ct => await CreateClient().GetByteArrayAsync(entry.Url, ct).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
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
        return new CloudflareHttpRangeStream(
            CreateClient(),
            entry.Url,
            baseOffset: 0,
            length: entry.Size > 0 ? entry.Size : -1,
            r2: cacheFileKey is not null ? _r2 : null,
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
        return new CloudflareHttpRangeStream(
            CreateClient(),
            entry.Url,
            baseOffset: offset,
            length: length,
            r2: cacheFileKey is not null ? _r2 : null,
            cacheVersion: cacheFileKey is not null ? _version : null,
            cacheFileKey: cacheFileKey);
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
