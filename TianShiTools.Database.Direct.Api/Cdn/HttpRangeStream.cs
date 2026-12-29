using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using TianShiTools.Database.Direct.Api.Cache;

namespace TianShiTools.Database.Direct.Api.Cdn;

/// <summary>
/// A read-only, seekable <see cref="Stream"/> backed by HTTP Range GET requests
/// (<c>Range: bytes=start-end</c>) with internal read-ahead chunk buffering
/// and optional version-scoped S3 caching for <c>.chk</c> range chunks.
/// Supports both full remote files and bounded slices <c>[baseOffset, baseOffset + length)</c>.
/// </summary>
public sealed class HttpRangeStream : Stream
{
    public const int DefaultBufferSize = 256 * 1024; // 256 KiB per-stream read-ahead buffer
    public const long DefaultChunkCacheSize = 256L * 1024 * 1024; // 256 MiB aligned .chk S3 cache chunk
    private const long ChunkMemorySpillThreshold = 16 * 1024 * 1024; // Spill > 16 MiB chunks to DeleteOnClose temp file

    private readonly HttpClient _httpClient;
    private readonly string _url;
    private readonly long _baseOffset;
    private readonly long _length;
    private readonly long _remoteFileLength;
    private readonly int _bufferSize;
    private readonly long _chunkCacheSize;
    private readonly S3CacheService? _s3Cache;
    private readonly string? _cacheVersion;
    private readonly string? _cacheFileKey;

    private byte[]? _buffer;
    private long _bufferStart = -1;
    private int _bufferCount;
    private long _position;
    private bool _disposed;

    public HttpRangeStream(
        HttpClient httpClient,
        string url,
        long baseOffset = 0,
        long length = -1,
        int bufferSize = DefaultBufferSize,
        S3CacheService? s3Cache = null,
        string? cacheVersion = null,
        string? cacheFileKey = null,
        long remoteFileLength = -1,
        long chunkCacheSize = DefaultChunkCacheSize)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrEmpty(url);
        ArgumentOutOfRangeException.ThrowIfNegative(baseOffset);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(bufferSize, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(chunkCacheSize, 0);

        _httpClient = httpClient;
        _url = url;
        _baseOffset = baseOffset;
        _length = length >= 0 ? length : ProbeRemoteLength(httpClient, url, baseOffset);
        _remoteFileLength = remoteFileLength > 0
            ? remoteFileLength
            : (baseOffset == 0 && _length > 0 ? _length : -1);
        _bufferSize = bufferSize;
        _chunkCacheSize = chunkCacheSize;
        _s3Cache = s3Cache;
        _cacheVersion = cacheVersion;
        _cacheFileKey = cacheFileKey;
    }

    private bool IsRangeCacheEnabled =>
        _s3Cache is { IsEnabled: true }
        && !string.IsNullOrEmpty(_cacheVersion)
        && !string.IsNullOrEmpty(_cacheFileKey);

    private static long ProbeRemoteLength(HttpClient httpClient, string url, long baseOffset)
    {
        using var headReq = new HttpRequestMessage(HttpMethod.Head, url);
        using var headResp = httpClient.Send(headReq, HttpCompletionOption.ResponseHeadersRead);
        headResp.EnsureSuccessStatusCode();

        if (headResp.Content.Headers.ContentLength is { } totalLength)
        {
            return Math.Max(0, totalLength - baseOffset);
        }

        throw new InvalidOperationException($"Remote resource '{url}' did not return a Content-Length header.");
    }

    public override bool CanRead => !_disposed;
    public override bool CanSeek => !_disposed;
    public override bool CanWrite => false;

    public override long Length
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _length;
        }
    }

    public override long Position
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _position;
        }
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Position cannot be negative.");
            _position = value;
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (target < 0)
            throw new IOException("Attempted to seek before the beginning of the stream.");

        _position = target;
        return _position;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (buffer.IsEmpty || _position >= _length)
            return 0;

        var remaining = _length - _position;
        var toRead = (int)Math.Min(buffer.Length, remaining);

        // Serve from read-ahead buffer if current position is cached
        if (TryReadFromBuffer(buffer[..toRead], out var cachedBytes))
            return cachedBytes;

        // Large reads bypass the small read-ahead buffer to complete in a single Range GET
        if (toRead >= _bufferSize)
        {
            var fetched = FetchRangeSync(_baseOffset + _position, buffer[..toRead]);
            _position += fetched;
            return fetched;
        }

        // Small read miss: refill read-ahead buffer starting at current position
        RefillBufferSync();
        return TryReadFromBuffer(buffer[..toRead], out cachedBytes) ? cachedBytes : 0;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (buffer.IsEmpty || _position >= _length)
            return 0;

        var remaining = _length - _position;
        var toRead = (int)Math.Min(buffer.Length, remaining);

        // Serve from read-ahead buffer if current position is cached
        if (TryReadFromBuffer(buffer.Span[..toRead], out var cachedBytes))
            return cachedBytes;

        // Large reads bypass the small read-ahead buffer to complete in a single Range GET
        if (toRead >= _bufferSize)
        {
            var fetched = await FetchRangeAsync(_baseOffset + _position, buffer[..toRead], cancellationToken)
                .ConfigureAwait(false);
            _position += fetched;
            return fetched;
        }

        // Small read miss: refill read-ahead buffer starting at current position
        await RefillBufferAsync(cancellationToken).ConfigureAwait(false);
        return TryReadFromBuffer(buffer.Span[..toRead], out cachedBytes) ? cachedBytes : 0;
    }

    private bool TryReadFromBuffer(Span<byte> destination, out int bytesRead)
    {
        if (_buffer is not null && _bufferStart >= 0 && _position >= _bufferStart)
        {
            var offsetInBuffer = _position - _bufferStart;
            if (offsetInBuffer < _bufferCount)
            {
                var available = (int)(_bufferCount - offsetInBuffer);
                var count = Math.Min(destination.Length, available);
                _buffer.AsSpan((int)offsetInBuffer, count).CopyTo(destination);
                _position += count;
                bytesRead = count;
                return true;
            }
        }

        bytesRead = 0;
        return false;
    }

    private void RefillBufferSync()
    {
        var chunkSize = (int)Math.Min(_bufferSize, _length - _position);
        if (chunkSize <= 0)
        {
            _bufferStart = -1;
            _bufferCount = 0;
            return;
        }

        _buffer ??= ArrayPool<byte>.Shared.Rent(_bufferSize);
        var fetched = FetchRangeSync(_baseOffset + _position, _buffer.AsSpan(0, chunkSize));
        _bufferStart = _position;
        _bufferCount = fetched;
    }

    private async ValueTask RefillBufferAsync(CancellationToken cancellationToken)
    {
        var chunkSize = (int)Math.Min(_bufferSize, _length - _position);
        if (chunkSize <= 0)
        {
            _bufferStart = -1;
            _bufferCount = 0;
            return;
        }

        _buffer ??= ArrayPool<byte>.Shared.Rent(_bufferSize);
        var fetched = await FetchRangeAsync(_baseOffset + _position, _buffer.AsMemory(0, chunkSize), cancellationToken)
            .ConfigureAwait(false);
        _bufferStart = _position;
        _bufferCount = fetched;
    }

    private int FetchRangeSync(long remoteStart, Span<byte> destination)
    {
        if (IsRangeCacheEnabled)
        {
            var rented = ArrayPool<byte>.Shared.Rent(destination.Length);
            try
            {
                var read = FetchAlignedChunksAsync(remoteStart, rented.AsMemory(0, destination.Length), CancellationToken.None)
                    .AsTask().GetAwaiter().GetResult();
                rented.AsSpan(0, read).CopyTo(destination);
                return read;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        return FetchRangeFromCdnSync(remoteStart, destination);
    }

    private async ValueTask<int> FetchRangeAsync(long remoteStart, Memory<byte> destination, CancellationToken cancellationToken)
    {
        if (IsRangeCacheEnabled)
        {
            return await FetchAlignedChunksAsync(remoteStart, destination, cancellationToken).ConfigureAwait(false);
        }

        return await FetchRangeFromCdnAsync(remoteStart, destination, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Serves <paramref name="destination"/> from fixed-size aligned <see cref="_chunkCacheSize"/> S3 chunks
    /// (e.g. 256 MiB). When the backing <c>.chk</c> file is at most <see cref="_chunkCacheSize"/> bytes,
    /// all reads across the entire file coalesce into a single complete CDN GET and a single S3 object,
    /// with subsequent reads fetching only the needed byte slice via S3 ByteRange.
    /// </summary>
    private async ValueTask<int> FetchAlignedChunksAsync(long remoteStart, Memory<byte> destination, CancellationToken cancellationToken)
    {
        var totalCopied = 0;
        var currentRemotePos = remoteStart;
        var remaining = destination.Length;

        while (remaining > 0)
        {
            var chunkIndex = currentRemotePos / _chunkCacheSize;
            var chunkStart = chunkIndex * _chunkCacheSize;
            var chunkEnd = _remoteFileLength > 0
                ? Math.Min(chunkStart + _chunkCacheSize, _remoteFileLength) - 1
                : chunkStart + _chunkCacheSize - 1;

            if (chunkEnd < currentRemotePos)
                break;

            var sliceStart = currentRemotePos - chunkStart;
            var availableInChunk = chunkEnd - currentRemotePos + 1;
            var sliceLength = (int)Math.Min(remaining, availableInChunk);
            var chunkLength = chunkEnd - chunkStart + 1;
            var isFullFile = chunkStart == 0 && _remoteFileLength > 0 && chunkEnd == _remoteFileLength - 1;
            var chunkKey = $"{_cacheFileKey}/{chunkStart}-{chunkEnd}";

            var sliceBytes = await _s3Cache!.GetOrCreateBytesRangeAsync(
                _cacheVersion!,
                category: "vfs/chk-range",
                key: chunkKey,
                rangeStart: sliceStart,
                rangeLength: sliceLength,
                contentType: "application/octet-stream",
                fullObjectFactory: ct => DownloadChunkToStreamAsync(chunkStart, chunkLength, isFullFile, ct),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            if (sliceBytes is null || sliceBytes.Length == 0)
                break;

            var toCopy = Math.Min(sliceLength, sliceBytes.Length);
            sliceBytes.AsSpan(0, toCopy).CopyTo(destination.Span.Slice(totalCopied, toCopy));
            totalCopied += toCopy;
            currentRemotePos += toCopy;
            remaining -= toCopy;

            if (toCopy < sliceLength)
                break;
        }

        return totalCopied;
    }

    private async Task<Stream?> DownloadChunkToStreamAsync(
        long chunkStart,
        long chunkLength,
        bool isFullFile,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _url);
        if (!isFullFile)
        {
            request.Headers.Range = new RangeHeaderValue(chunkStart, chunkStart + chunkLength - 1);
        }

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return new MemoryStream([], writable: false);

        response.EnsureSuccessStatusCode();
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.OK && chunkStart > 0)
        {
            await SkipBytesAsync(responseStream, chunkStart, cancellationToken).ConfigureAwait(false);
        }

        Stream output = chunkLength <= ChunkMemorySpillThreshold
            ? new MemoryStream((int)chunkLength)
            : new FileStream(
                Path.Combine(Path.GetTempPath(), $"tianshi-chk-{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None,
                bufferSize: 128 * 1024,
                options: FileOptions.Asynchronous | FileOptions.DeleteOnClose);

        try
        {
            if (isFullFile)
            {
                await responseStream.CopyToAsync(output, 128 * 1024, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var copyBuf = ArrayPool<byte>.Shared.Rent(128 * 1024);
                try
                {
                    var left = chunkLength;
                    while (left > 0)
                    {
                        var toRead = (int)Math.Min(copyBuf.Length, left);
                        var read = await responseStream.ReadAsync(copyBuf.AsMemory(0, toRead), cancellationToken)
                            .ConfigureAwait(false);
                        if (read == 0)
                            break;
                        await output.WriteAsync(copyBuf.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        left -= read;
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(copyBuf);
                }
            }

            output.Position = 0;
            return output;
        }
        catch
        {
            await output.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private int FetchRangeFromCdnSync(long remoteStart, Span<byte> destination)
    {
        var remoteEnd = remoteStart + destination.Length - 1;
        using var request = new HttpRequestMessage(HttpMethod.Get, _url);
        request.Headers.Range = new RangeHeaderValue(remoteStart, remoteEnd);

        using var response = _httpClient.Send(request, HttpCompletionOption.ResponseHeadersRead);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return 0;

        response.EnsureSuccessStatusCode();
        using var responseStream = response.Content.ReadAsStream();

        if (response.StatusCode == HttpStatusCode.OK && remoteStart > 0)
        {
            SkipBytesSync(responseStream, remoteStart);
        }

        return ReadUpToSync(responseStream, destination);
    }

    private async ValueTask<int> FetchRangeFromCdnAsync(long remoteStart, Memory<byte> destination, CancellationToken cancellationToken)
    {
        var remoteEnd = remoteStart + destination.Length - 1;
        using var request = new HttpRequestMessage(HttpMethod.Get, _url);
        request.Headers.Range = new RangeHeaderValue(remoteStart, remoteEnd);

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return 0;

        response.EnsureSuccessStatusCode();
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.OK && remoteStart > 0)
        {
            await SkipBytesAsync(responseStream, remoteStart, cancellationToken).ConfigureAwait(false);
        }

        return await ReadUpToAsync(responseStream, destination, cancellationToken).ConfigureAwait(false);
    }

    private static int ReadUpToSync(Stream stream, Span<byte> destination)
    {
        var totalRead = 0;
        while (totalRead < destination.Length)
        {
            var read = stream.Read(destination[totalRead..]);
            if (read == 0)
                break;
            totalRead += read;
        }
        return totalRead;
    }

    private static async ValueTask<int> ReadUpToAsync(Stream stream, Memory<byte> destination, CancellationToken cancellationToken)
    {
        var totalRead = 0;
        while (totalRead < destination.Length)
        {
            var read = await stream.ReadAsync(destination[totalRead..], cancellationToken).ConfigureAwait(false);
            if (read == 0)
                break;
            totalRead += read;
        }
        return totalRead;
    }

    private static void SkipBytesSync(Stream stream, long bytesToSkip)
    {
        var scratch = ArrayPool<byte>.Shared.Rent(16384);
        try
        {
            var remaining = bytesToSkip;
            while (remaining > 0)
            {
                var toRead = (int)Math.Min(scratch.Length, remaining);
                var read = stream.Read(scratch, 0, toRead);
                if (read == 0)
                    break;
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    private static async ValueTask SkipBytesAsync(Stream stream, long bytesToSkip, CancellationToken cancellationToken)
    {
        var scratch = ArrayPool<byte>.Shared.Rent(16384);
        try
        {
            var remaining = bytesToSkip;
            while (remaining > 0)
            {
                var toRead = (int)Math.Min(scratch.Length, remaining);
                var read = await stream.ReadAsync(scratch.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    break;
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    public override void Flush()
    {
        // Read-only stream
    }

    public override void SetLength(long value)
        => throw new NotSupportedException("HttpRangeStream is read-only.");

    public override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException("HttpRangeStream is read-only.");

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            if (_buffer is not null)
            {
                ArrayPool<byte>.Shared.Return(_buffer);
                _buffer = null;
            }
        }

        base.Dispose(disposing);
    }
}
