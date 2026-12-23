using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using TianShiTools.Database.Cloudflare.Api.Storage;

namespace TianShiTools.Database.Cloudflare.Api.Cdn;

/// <summary>
/// Read-only seekable <see cref="Stream"/> backed by HTTP Range GET requests with a pooled 128 KiB read-ahead buffer.
/// Unlike Direct.API, R2 range fragment caching (<c>vfs/chk-range</c>) is disabled by default
/// to avoid R2 Class A write amplification.
/// </summary>
public sealed class CloudflareHttpRangeStream : Stream
{
    public const int DefaultBufferSize = 128 * 1024;

    private readonly HttpClient _httpClient;
    private readonly string _url;
    private readonly long _baseOffset;
    private readonly long _length;
    private readonly int _bufferSize;
    private readonly R2StorageService? _r2;
    private readonly string? _cacheVersion;
    private readonly string? _cacheFileKey;

    private byte[]? _buffer;
    private long _bufferStart = -1;
    private int _bufferCount;
    private long _position;
    private bool _disposed;

    public CloudflareHttpRangeStream(
        HttpClient httpClient,
        string url,
        long baseOffset = 0,
        long length = -1,
        int bufferSize = DefaultBufferSize,
        R2StorageService? r2 = null,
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
        _r2 = r2;
        _cacheVersion = cacheVersion;
        _cacheFileKey = cacheFileKey;
    }

    private bool IsRangeCacheEnabled =>
        _r2 is { IsEnabled: true, Options.EnableChkRangeCache: true }
        && !string.IsNullOrEmpty(_cacheVersion)
        && !string.IsNullOrEmpty(_cacheFileKey);

    private static long ProbeRemoteLength(HttpClient httpClient, string url, long baseOffset)
    {
        using var headReq = new HttpRequestMessage(HttpMethod.Head, url);
        using var headResp = httpClient.Send(headReq, HttpCompletionOption.ResponseHeadersRead);
        headResp.EnsureSuccessStatusCode();

        if (headResp.Content.Headers.ContentLength is { } totalLength)
            return Math.Max(0, totalLength - baseOffset);

        throw new InvalidOperationException($"Remote resource '{url}' did not return Content-Length.");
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
                throw new ArgumentOutOfRangeException(nameof(value));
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
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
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

        var toRead = (int)Math.Min(buffer.Length, _length - _position);
        if (TryReadFromBuffer(buffer[..toRead], out var cachedBytes))
            return cachedBytes;

        if (toRead >= _bufferSize)
        {
            var fetched = FetchRangeSync(_baseOffset + _position, buffer[..toRead]);
            _position += fetched;
            return fetched;
        }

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

        var toRead = (int)Math.Min(buffer.Length, _length - _position);
        if (TryReadFromBuffer(buffer.Span[..toRead], out var cachedBytes))
            return cachedBytes;

        if (toRead >= _bufferSize)
        {
            var fetched = await FetchRangeAsync(_baseOffset + _position, buffer[..toRead], cancellationToken)
                .ConfigureAwait(false);
            _position += fetched;
            return fetched;
        }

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
                var count = Math.Min(destination.Length, (int)(_bufferCount - offsetInBuffer));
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
        if (IsRangeCacheEnabled)
        {
            var key = _r2!.BuildVersionedKey(_cacheVersion!, "vfs/chk-range", $"{_cacheFileKey}/{remoteStart}-{remoteStart + requestedLength - 1}");
            var cached = _r2.GetOrCreateBytesAsync(
                key,
                "application/octet-stream",
                ct => FetchRangeBytesFromCdnAsync(remoteStart, requestedLength, ct),
                CancellationToken.None).GetAwaiter().GetResult();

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
        if (IsRangeCacheEnabled)
        {
            var key = _r2!.BuildVersionedKey(_cacheVersion!, "vfs/chk-range", $"{_cacheFileKey}/{remoteStart}-{remoteStart + destination.Length - 1}");
            var cached = await _r2.GetOrCreateBytesAsync(
                key,
                "application/octet-stream",
                ct => FetchRangeBytesFromCdnAsync(remoteStart, destination.Length, ct),
                cancellationToken).ConfigureAwait(false);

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
        if (read == 0) return [];
        if (read == requestedLength) return buffer;
        var trimmed = new byte[read];
        Buffer.BlockCopy(buffer, 0, trimmed, 0, read);
        return trimmed;
    }

    private int FetchRangeFromCdnSync(long remoteStart, Span<byte> destination)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _url);
        request.Headers.Range = new RangeHeaderValue(remoteStart, remoteStart + destination.Length - 1);

        using var response = _httpClient.Send(request, HttpCompletionOption.ResponseHeadersRead);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return 0;

        response.EnsureSuccessStatusCode();
        using var responseStream = response.Content.ReadAsStream();
        if (response.StatusCode == HttpStatusCode.OK && remoteStart > 0)
            SkipBytesSync(responseStream, remoteStart);

        var totalRead = 0;
        while (totalRead < destination.Length)
        {
            var read = responseStream.Read(destination[totalRead..]);
            if (read == 0) break;
            totalRead += read;
        }

        return totalRead;
    }

    private async ValueTask<int> FetchRangeFromCdnAsync(long remoteStart, Memory<byte> destination, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _url);
        request.Headers.Range = new RangeHeaderValue(remoteStart, remoteStart + destination.Length - 1);

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return 0;

        response.EnsureSuccessStatusCode();
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.OK && remoteStart > 0)
            await SkipBytesAsync(responseStream, remoteStart, cancellationToken).ConfigureAwait(false);

        var totalRead = 0;
        while (totalRead < destination.Length)
        {
            var read = await responseStream.ReadAsync(destination[totalRead..], cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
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
                var read = stream.Read(scratch, 0, (int)Math.Min(scratch.Length, remaining));
                if (read == 0) break;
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
                var read = await stream.ReadAsync(scratch.AsMemory(0, (int)Math.Min(scratch.Length, remaining)), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0) break;
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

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
