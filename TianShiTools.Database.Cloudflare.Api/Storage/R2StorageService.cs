using System.Collections.Concurrent;
using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;

namespace TianShiTools.Database.Cloudflare.Api.Storage;

public readonly record struct R2StreamPayload(Stream Content, string ContentType);

public sealed record R2StreamResult(
    Stream Content,
    string ContentType,
    string? ETag,
    bool FromCache,
    long? ContentLength = null,
    string? ContentRange = null,
    bool IsPartialContent = false);

/// <summary>
/// Dual-track Cloudflare R2 object storage service (via S3-compatible API):
/// - Versioned track: <c>{prefix}/v/{version}/{category}/{key}</c> (DataTables, I18n, VFS/Audio indexes, sharded lookups)
/// - Shared track:    <c>{prefix}/shared/{category}/{key}</c> (Cross-version immutable media: WebP, MP3, WebM)
/// Designed for low-memory streaming with automatic multipart uploads and per-key single-flight locking.
/// </summary>
public sealed class R2StorageService : IDisposable
{
    private const int MultipartChunkSize = 5 * 1024 * 1024; // 5 MiB minimum S3/R2 part size

    private readonly R2StorageOptions _options;
    private readonly IAmazonS3? _s3Client;
    private readonly ILogger<R2StorageService> _logger;
    private readonly ConcurrentDictionary<string, RefCountedLock> _keyLocks = new(StringComparer.Ordinal);

    public R2StorageService(IOptions<R2StorageOptions> options, ILogger<R2StorageService> logger)
    {
        _options = options.Value;
        _logger = logger;

        if (_options.IsActive)
        {
            _s3Client = CreateS3Client(_options);
            _logger.LogInformation(
                "R2 storage enabled (Bucket={bucket}, ServiceUrl={serviceUrl}, Prefix={prefix}, ChkRangeCache={chkRange})",
                _options.BucketName,
                string.IsNullOrWhiteSpace(_options.ServiceUrl) ? "(default)" : _options.ServiceUrl,
                _options.KeyPrefix,
                _options.EnableChkRangeCache);
        }
        else
        {
            _logger.LogInformation("R2 storage disabled; serving directly from CDN streams.");
        }
    }

    public bool IsEnabled => _s3Client is not null;
    public R2StorageOptions Options => _options;

    public SpillToDiskStream CreateSpillStream(string tempPrefix = "tianshi-cf-")
        => new(_options.SpillToDiskThresholdBytes, tempPrefix);

    public string BuildVersionedKey(string version, string category, string key)
    {
        var cleanPrefix = _options.KeyPrefix.Trim('/');
        var cleanVersion = version.Trim('/');
        var cleanCategory = category.Trim('/');
        var cleanKey = key.Replace('\\', '/').TrimStart('/');

        var suffix = string.IsNullOrEmpty(cleanKey)
            ? $"v/{cleanVersion}/{cleanCategory}"
            : $"v/{cleanVersion}/{cleanCategory}/{cleanKey}";

        return string.IsNullOrEmpty(cleanPrefix) ? suffix : $"{cleanPrefix}/{suffix}";
    }

    public string BuildSharedKey(string category, string key)
    {
        var cleanPrefix = _options.KeyPrefix.Trim('/');
        var cleanCategory = category.Trim('/');
        var cleanKey = key.Replace('\\', '/').TrimStart('/');

        var suffix = string.IsNullOrEmpty(cleanKey)
            ? $"shared/{cleanCategory}"
            : $"shared/{cleanCategory}/{cleanKey}";

        return string.IsNullOrEmpty(cleanPrefix) ? suffix : $"{cleanPrefix}/{suffix}";
    }

    public async Task<HashSet<string>> ListPrefixKeysAsync(
        string objectPrefix,
        CancellationToken cancellationToken = default)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (_s3Client is null)
            return keys;

        var prefix = objectPrefix.EndsWith('/') ? objectPrefix : $"{objectPrefix}/";
        try
        {
            string? continuationToken = null;
            do
            {
                var response = await _s3Client.ListObjectsV2Async(new ListObjectsV2Request
                {
                    BucketName = _options.BucketName,
                    Prefix = prefix,
                    ContinuationToken = continuationToken,
                }, cancellationToken).ConfigureAwait(false);

                if (response.S3Objects is not null)
                {
                    foreach (var obj in response.S3Objects)
                    {
                        if (obj.Key is { Length: > 0 } fullKey && fullKey.StartsWith(prefix, StringComparison.Ordinal))
                        {
                            keys.Add(fullKey[prefix.Length..]);
                        }
                    }
                }

                continuationToken = response.IsTruncated == true ? response.NextContinuationToken : null;
            }
            while (!string.IsNullOrEmpty(continuationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 ListObjectsV2 failed for prefix '{prefix}'.", prefix);
        }

        return keys;
    }

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        if (_s3Client is null)
            return false;

        try
        {
            await _s3Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
            }, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex))
        {
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 HEAD failed for key '{objectKey}'.", objectKey);
            return false;
        }
    }

    public async Task<bool> DeleteObjectAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        if (_s3Client is null)
            return false;

        try
        {
            await _s3Client.DeleteObjectAsync(new DeleteObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
            }, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 DELETE failed for key '{objectKey}'.", objectKey);
            return false;
        }
    }

    public async Task<R2StreamResult?> TryGetStreamAsync(
        string objectKey,
        string defaultContentType,
        string? rangeHeader = null,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is null)
            return null;

        try
        {
            var request = new GetObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
            };

            if (!string.IsNullOrWhiteSpace(rangeHeader))
            {
                request.ByteRange = new ByteRange(rangeHeader);
            }

            var response = await _s3Client.GetObjectAsync(request, cancellationToken).ConfigureAwait(false);
            var contentType = string.IsNullOrWhiteSpace(response.Headers.ContentType)
                ? defaultContentType
                : response.Headers.ContentType;
            var etag = response.ETag?.Trim('"');
            var isPartial = response.HttpStatusCode == HttpStatusCode.PartialContent
                            || !string.IsNullOrWhiteSpace(response.ContentRange);

            return new R2StreamResult(
                new S3ObjectResponseStream(response),
                contentType,
                etag,
                FromCache: true,
                ContentLength: response.ContentLength >= 0 ? response.ContentLength : null,
                ContentRange: response.ContentRange,
                IsPartialContent: isPartial);
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex))
        {
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 GET stream failed for key '{objectKey}'.", objectKey);
            return null;
        }
    }

    public async Task<byte[]?> TryGetBytesAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var result = await TryGetBytesWithETagAsync(objectKey, cancellationToken).ConfigureAwait(false);
        return result?.Data;
    }

    public async Task<(byte[] Data, string? ETag)?> TryGetBytesWithETagAsync(
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is null)
            return null;

        try
        {
            using var response = await _s3Client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
            }, cancellationToken).ConfigureAwait(false);

            var capacity = response.ContentLength is > 0 and <= int.MaxValue ? (int)response.ContentLength : 0;
            using var ms = capacity > 0 ? new MemoryStream(capacity) : new MemoryStream();
            await response.ResponseStream.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
            return (ms.ToArray(), response.ETag);
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex))
        {
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 GET bytes failed for key '{objectKey}'.", objectKey);
            return null;
        }
    }

    /// <summary>
    /// Atomically creates an object only if it does not already exist (<c>If-None-Match: *</c>).
    /// Returns the new ETag on success, or <c>null</c> if the object already exists (HTTP 412).
    /// </summary>
    public async Task<string?> TryPutBytesIfNotExistsAsync(
        string objectKey,
        byte[] data,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is null)
            return null;

        try
        {
            await using var ms = new MemoryStream(data, writable: false);
            var response = await _s3Client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                InputStream = ms,
                ContentType = contentType,
                AutoCloseStream = false,
                DisablePayloadSigning = true,
                IfNoneMatch = "*",
            }, cancellationToken).ConfigureAwait(false);

            return response.ETag;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 conditional PUT (If-None-Match: *) failed for key '{objectKey}'.", objectKey);
            return null;
        }
    }

    /// <summary>
    /// Atomically replaces an object only if its current ETag matches <paramref name="expectedETag"/> (<c>If-Match</c>).
    /// Returns the new ETag on success, or <c>null</c> if the ETag no longer matches (HTTP 412/404).
    /// </summary>
    public async Task<string?> TryPutBytesIfMatchAsync(
        string objectKey,
        byte[] data,
        string contentType,
        string expectedETag,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is null || string.IsNullOrWhiteSpace(expectedETag))
            return null;

        var quotedEtag = expectedETag.StartsWith('"') && expectedETag.EndsWith('"')
            ? expectedETag
            : $"\"{expectedETag.Trim('"')}\"";

        try
        {
            await using var ms = new MemoryStream(data, writable: false);
            var response = await _s3Client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                InputStream = ms,
                ContentType = contentType,
                AutoCloseStream = false,
                DisablePayloadSigning = true,
                IfMatch = quotedEtag,
            }, cancellationToken).ConfigureAwait(false);

            return response.ETag;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed || IsNotFound(ex))
        {
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 conditional PUT (If-Match) failed for key '{objectKey}'.", objectKey);
            return null;
        }
    }

    public async Task<byte[]?> GetOrCreateBytesAsync(
        string objectKey,
        string contentType,
        Func<CancellationToken, Task<byte[]?>> factory,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is not null)
        {
            var hit = await TryGetBytesAsync(objectKey, cancellationToken).ConfigureAwait(false);
            if (hit is not null)
                return hit;
        }

        var keyLock = AcquireLock(objectKey);
        try
        {
            await keyLock.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_s3Client is not null)
                {
                    var hit = await TryGetBytesAsync(objectKey, cancellationToken).ConfigureAwait(false);
                    if (hit is not null)
                        return hit;
                }

                var data = await factory(cancellationToken).ConfigureAwait(false);
                if (data is null)
                    return null;

                if (_s3Client is not null)
                {
                    await PutBytesAsync(objectKey, data, contentType, cancellationToken).ConfigureAwait(false);
                }

                return data;
            }
            finally
            {
                keyLock.Semaphore.Release();
            }
        }
        finally
        {
            ReleaseLock(objectKey, keyLock);
        }
    }

    /// <summary>
    /// Low-memory streaming cache-aside helper: checks R2 first; on miss, invokes <paramref name="factory"/>
    /// under a single-flight lock (returning a seekable stream such as <see cref="SpillToDiskStream"/>),
    /// streams it directly to R2 (with multipart upload for large files), resets position to 0, and returns it.
    /// </summary>
    public async Task<R2StreamResult?> GetOrCreateStreamAsync(
        string objectKey,
        string defaultContentType,
        Func<CancellationToken, Task<R2StreamPayload?>> factory,
        string? rangeHeader = null,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is not null)
        {
            var hit = await TryGetStreamAsync(objectKey, defaultContentType, rangeHeader, cancellationToken)
                .ConfigureAwait(false);
            if (hit is not null)
                return hit;
        }

        var keyLock = AcquireLock(objectKey);
        try
        {
            await keyLock.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_s3Client is not null)
                {
                    var hit = await TryGetStreamAsync(objectKey, defaultContentType, rangeHeader, cancellationToken)
                        .ConfigureAwait(false);
                    if (hit is not null)
                        return hit;
                }

                var payload = await factory(cancellationToken).ConfigureAwait(false);
                if (payload is null)
                    return null;

                var stream = payload.Value.Content;
                var contentType = string.IsNullOrWhiteSpace(payload.Value.ContentType)
                    ? defaultContentType
                    : payload.Value.ContentType;

                string? etag = null;
                if (_s3Client is not null && stream.CanSeek)
                {
                    stream.Position = 0;
                    etag = await PutStreamAsync(objectKey, stream, contentType, cancellationToken)
                        .ConfigureAwait(false);
                    stream.Position = 0;
                }

                return new R2StreamResult(
                    stream,
                    contentType,
                    etag,
                    FromCache: false,
                    ContentLength: stream.CanSeek ? stream.Length : null);
            }
            finally
            {
                keyLock.Semaphore.Release();
            }
        }
        finally
        {
            ReleaseLock(objectKey, keyLock);
        }
    }

    public async Task<string?> PutBytesAsync(
        string objectKey,
        byte[] data,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is null)
            return null;

        await using var ms = new MemoryStream(data, writable: false);
        return await PutStreamAsync(objectKey, ms, contentType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Uploads a seekable stream to R2. Automatically switches to S3 Multipart Upload
    /// when stream length exceeds <see cref="R2StorageOptions.MultipartUploadThresholdBytes"/>.
    /// </summary>
    public async Task<string?> PutStreamAsync(
        string objectKey,
        Stream stream,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (_s3Client is null)
            return null;

        try
        {
            if (stream.CanSeek)
                stream.Position = 0;

            if (stream.CanSeek && stream.Length >= _options.MultipartUploadThresholdBytes)
            {
                return await PutStreamMultipartAsync(objectKey, stream, contentType, cancellationToken)
                    .ConfigureAwait(false);
            }

            var response = await _s3Client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                InputStream = stream,
                ContentType = contentType,
                AutoCloseStream = false,
                DisablePayloadSigning = true,
            }, cancellationToken).ConfigureAwait(false);

            return response.ETag?.Trim('"');
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 PUT failed for key '{objectKey}'.", objectKey);
            return null;
        }
    }

    private async Task<string?> PutStreamMultipartAsync(
        string objectKey,
        Stream stream,
        string contentType,
        CancellationToken cancellationToken)
    {
        var initResp = await _s3Client!.InitiateMultipartUploadAsync(new InitiateMultipartUploadRequest
        {
            BucketName = _options.BucketName,
            Key = objectKey,
            ContentType = contentType,
        }, cancellationToken).ConfigureAwait(false);

        var uploadId = initResp.UploadId;
        var partETags = new List<PartETag>();
        try
        {
            var totalLength = stream.Length;
            long position = 0;
            var partNumber = 1;

            while (position < totalLength)
            {
                var partSize = Math.Min(MultipartChunkSize, totalLength - position);
                var uploadResp = await _s3Client.UploadPartAsync(new UploadPartRequest
                {
                    BucketName = _options.BucketName,
                    Key = objectKey,
                    UploadId = uploadId,
                    PartNumber = partNumber,
                    PartSize = partSize,
                    InputStream = stream,
                    IsLastPart = position + partSize >= totalLength,
                    DisablePayloadSigning = true,
                }, cancellationToken).ConfigureAwait(false);

                partETags.Add(new PartETag(partNumber, uploadResp.ETag));
                position += partSize;
                partNumber++;
            }

            var completeResp = await _s3Client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                UploadId = uploadId,
                PartETags = partETags,
            }, cancellationToken).ConfigureAwait(false);

            return completeResp.ETag?.Trim('"');
        }
        catch
        {
            try
            {
                await _s3Client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest
                {
                    BucketName = _options.BucketName,
                    Key = objectKey,
                    UploadId = uploadId,
                }, CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // best effort
            }

            throw;
        }
    }

    private static bool IsNotFound(AmazonS3Exception ex)
        => ex.StatusCode == HttpStatusCode.NotFound
           || string.Equals(ex.ErrorCode, "NotFound", StringComparison.Ordinal)
           || string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.Ordinal);

    private static AmazonS3Client CreateS3Client(R2StorageOptions options)
    {
        var config = new AmazonS3Config
        {
            ForcePathStyle = options.ForcePathStyle,
        };

        if (!string.IsNullOrWhiteSpace(options.ServiceUrl))
        {
            config.ServiceURL = options.ServiceUrl;
            if (!string.IsNullOrWhiteSpace(options.Region))
            {
                config.AuthenticationRegion = options.Region;
            }
        }
        else if (!string.IsNullOrWhiteSpace(options.Region))
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        }

        if (!string.IsNullOrWhiteSpace(options.AccessKey) && !string.IsNullOrWhiteSpace(options.SecretKey))
        {
            var credentials = new BasicAWSCredentials(options.AccessKey, options.SecretKey);
            return new AmazonS3Client(credentials, config);
        }

        return new AmazonS3Client(config);
    }

    private RefCountedLock AcquireLock(string key)
    {
        while (true)
        {
            var entry = _keyLocks.GetOrAdd(key, static _ => new RefCountedLock());
            if (entry.TryAddRef())
                return entry;
        }
    }

    private void ReleaseLock(string key, RefCountedLock entry)
    {
        if (entry.ReleaseRef())
        {
            _keyLocks.TryRemove(new KeyValuePair<string, RefCountedLock>(key, entry));
            entry.Semaphore.Dispose();
        }
    }

    public void Dispose() => _s3Client?.Dispose();

    private sealed class RefCountedLock
    {
        private int _refCount;
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public bool TryAddRef()
        {
            while (true)
            {
                var current = Volatile.Read(ref _refCount);
                if (current < 0)
                    return false;
                if (Interlocked.CompareExchange(ref _refCount, current + 1, current) == current)
                    return true;
            }
        }

        public bool ReleaseRef()
        {
            while (true)
            {
                var current = Volatile.Read(ref _refCount);
                var next = current == 1 ? -1 : current - 1;
                if (Interlocked.CompareExchange(ref _refCount, next, current) == current)
                    return next < 0;
            }
        }
    }

    private sealed class S3ObjectResponseStream(GetObjectResponse response) : Stream
    {
        private readonly Stream _inner = response.ResponseStream;
        private bool _disposed;

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => response.ContentLength >= 0 ? response.ContentLength : _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => _inner.Read(buffer);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _inner.ReadAsync(buffer, cancellationToken);
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            => _inner.CopyToAsync(destination, bufferSize, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (disposing)
                {
                    _inner.Dispose();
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
                await _inner.DisposeAsync().ConfigureAwait(false);
                response.Dispose();
            }
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
