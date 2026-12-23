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
    public const int DefaultBufferSize = 16 * 1024 * 1024; // 16 MiB read-ahead / .chk S3 cache chunk

    private readonly HttpClient _httpClient;
    private readonly string _url;
    private readonly long _baseOffset;
    private readonly long _length;
    private readonly int _bufferSize;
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
        string? cacheFileKey = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrEmpty(url);
        ArgumentOutOfRangeException.ThrowIfNegative(baseOffset);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(bufferSize, 0);

        _httpClient = httpClient;
        _url = url;
        _baseOffset = baseOffset;
        _length = length >= 0 ? length : ProbeRemoteLength(httpClient, url, baseOffset);
        _bufferSize = bufferSize;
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
        var requestedLength = destination.Length;
        var remoteEnd = remoteStart + requestedLength - 1;
        if (IsRangeCacheEnabled)
        {
            var rangeKey = $"{_cacheFileKey}/{remoteStart}-{remoteEnd}";
            var cached = _s3Cache!.GetOrCreateBytesAsync(
                _cacheVersion!,
                category: "vfs/chk-range",
                key: rangeKey,
                contentType: "application/octet-stream",
                factory: ct => FetchRangeBytesFromCdnAsync(remoteStart, requestedLength, ct),
                cancellationToken: CancellationToken.None).GetAwaiter().GetResult();

            if (cached is null || cached.Length == 0)
                return 0;

            var toCopy = Math.Min(requestedLength, cached.Length);
            cached.AsSpan(0, toCopy).CopyTo(destination);
            return toCopy;
        }

        return FetchRangeFromCdnSync(remoteStart, destination);
    }

    private async ValueTask<int> FetchRangeAsync(long remoteStart, Memory<byte> destination, CancellationToken cancellationToken)
    {
        var remoteEnd = remoteStart + destination.Length - 1;
        if (IsRangeCacheEnabled)
        {
            var rangeKey = $"{_cacheFileKey}/{remoteStart}-{remoteEnd}";
            var cached = await _s3Cache!.GetOrCreateBytesAsync(
                _cacheVersion!,
                category: "vfs/chk-range",
                key: rangeKey,
                contentType: "application/octet-stream",
                factory: ct => FetchRangeBytesFromCdnAsync(remoteStart, destination.Length, ct),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            if (cached is null || cached.Length == 0)
                return 0;

            var toCopy = Math.Min(destination.Length, cached.Length);
            cached.AsSpan(0, toCopy).CopyTo(destination.Span);
            return toCopy;
        }

        return await FetchRangeFromCdnAsync(remoteStart, destination, cancellationToken).ConfigureAwait(false);
    }

    private async Task<byte[]?> FetchRangeBytesFromCdnAsync(long remoteStart, int requestedLength, CancellationToken cancellationToken)
    {
        var buffer = new byte[requestedLength];
        var read = await FetchRangeFromCdnAsync(remoteStart, buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0)
            return [];
        if (read == requestedLength)
            return buffer;

        var trimmed = new byte[read];
        Buffer.BlockCopy(buffer, 0, trimmed, 0, read);
        return trimmed;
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
