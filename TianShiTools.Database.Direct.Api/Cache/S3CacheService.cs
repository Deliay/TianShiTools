using System.Collections.Concurrent;
using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;

namespace TianShiTools.Database.Direct.Api.Cache;

public readonly record struct S3CachePayload(byte[] Data, string ContentType);

public readonly record struct S3CacheStreamPayload(Stream Content, string ContentType);

public sealed record S3CacheResult(Stream Content, string ContentType, string? ETag, bool FromCache);

public sealed record S3CacheRangeResult(
    Stream Content,
    string ContentType,
    string? ETag,
    bool FromCache,
    long? ContentLength = null,
    string? ContentRange = null,
    bool IsPartialContent = false);

public enum S3CacheTrack
{
    Versioned,
    Shared,
}

/// <summary>
/// Dual-track S3 object cache with per-key single-flight locking and graceful degradation
/// to direct CDN unpacking when disabled or when S3 experiences transient errors:
/// - Versioned track: <c>{prefix}/v/{version}/{category}/{key}</c> (DataTables, I18n, VFS/Audio indexes)
/// - Shared track:    <c>{prefix}/shared/{category}/{key}</c> (Cross-version immutable media: WebP, MP3, WebM)
/// </summary>
public sealed class S3CacheService : IDisposable
{
    private readonly S3CacheOptions _options;
    private readonly IAmazonS3? _s3Client;
    private readonly ILogger<S3CacheService> _logger;
    private readonly ConcurrentDictionary<string, RefCountedLock> _keyLocks = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _backgroundFills = new(StringComparer.Ordinal);

    public S3CacheService(IOptions<S3CacheOptions> options, ILogger<S3CacheService> logger)
    {
        _options = options.Value;
        _logger = logger;

        if (_options.IsActive)
        {
            _s3Client = CreateS3Client(_options);
            _logger.LogInformation(
                "S3 cache enabled (Bucket={bucket}, ServiceUrl={serviceUrl}, Region={region}, Prefix={prefix})",
                _options.BucketName,
                string.IsNullOrWhiteSpace(_options.ServiceUrl) ? "(AWS default)" : _options.ServiceUrl,
                _options.Region,
                _options.KeyPrefix);
        }
        else
        {
            _logger.LogInformation("S3 cache disabled; serving directly from CDN streams.");
        }
    }

    public bool IsEnabled => _s3Client is not null;
    public S3CacheOptions Options => _options;

    /// <summary>
    /// Lists all existing object keys under the selected track/category prefix
    /// returned relative to the category prefix. Used by table preloading to skip already-cached tables in bulk.
    /// </summary>
    public async Task<HashSet<string>> ListCategoryKeysAsync(
        string version,
        string category,
        CancellationToken cancellationToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (_s3Client is null)
            return keys;

        var prefix = BuildObjectKey(version, category, string.Empty, track);
        if (!prefix.EndsWith('/'))
            prefix += "/";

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
            _logger.LogWarning(ex, "S3 ListObjectsV2 failed for prefix '{prefix}'; will check keys individually.", prefix);
        }

        return keys;
    }

    /// <summary>
    /// Ensures an object exists in S3 without downloading its body if it is already present.
    /// </summary>
    public async Task<bool> EnsureCachedAsync(
        string version,
        string category,
        string key,
        string contentType,
        Func<CancellationToken, Task<byte[]?>> factory,
        CancellationToken cancellationToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        if (_s3Client is null)
            return false;

        var objectKey = BuildObjectKey(version, category, key, track);
        if (await ExistsInS3Async(objectKey, cancellationToken).ConfigureAwait(false))
            return false;

        var keyLock = AcquireLock(objectKey);
        try
        {
            await keyLock.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (await ExistsInS3Async(objectKey, cancellationToken).ConfigureAwait(false))
                    return false;

                var data = await factory(cancellationToken).ConfigureAwait(false);
                if (data is null)
                    return false;

                await TryPutToS3Async(objectKey, data, contentType, cancellationToken).ConfigureAwait(false);
                return true;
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

    private async Task<bool> ExistsInS3Async(string objectKey, CancellationToken cancellationToken)
    {
        try
        {
            await _s3Client!.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
            }, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound
                                           || string.Equals(ex.ErrorCode, "NotFound", StringComparison.Ordinal)
                                           || string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.Ordinal))
        {
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 HEAD failed for key '{objectKey}'.", objectKey);
            return false;
        }
    }

    private static AmazonS3Client CreateS3Client(S3CacheOptions options)
    {
        var config = new AmazonS3Config
        {
            ForcePathStyle = options.ForcePathStyle,
            Timeout = TimeSpan.FromMinutes(5),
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

    private string BuildObjectKey(string version, string category, string key, S3CacheTrack track)
        => track == S3CacheTrack.Shared
            ? BuildSharedKey(category, key)
            : BuildVersionedKey(version, category, key);

    /// <summary>
    /// Attempts to stream a cached object from S3 for the selected track.
    /// On cache miss, executes <paramref name="factory"/> under a per-key single-flight lock,
    /// uploads the unpacked result to S3, and returns it.
    /// </summary>
    public async Task<S3CacheResult?> GetOrCreateAsync(
        string version,
        string category,
        string key,
        string defaultContentType,
        Func<CancellationToken, Task<S3CachePayload?>> factory,
        CancellationToken cancellationToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        var objectKey = BuildObjectKey(version, category, key, track);

        // Fast path: check S3 before acquiring per-key lock
        if (_s3Client is not null)
        {
            var hit = await TryGetFromS3Async(objectKey, defaultContentType, cancellationToken).ConfigureAwait(false);
            if (hit is not null)
                return hit;
        }

        // Single-flight lock per object key so concurrent misses don't duplicate CDN unpacking
        var keyLock = AcquireLock(objectKey);
        try
        {
            await keyLock.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Double-check S3 after acquiring lock in case another caller just populated it
                if (_s3Client is not null)
                {
                    var hit = await TryGetFromS3Async(objectKey, defaultContentType, cancellationToken).ConfigureAwait(false);
                    if (hit is not null)
                        return hit;
                }

                var payload = await factory(cancellationToken).ConfigureAwait(false);
                if (payload is null)
                    return null;

                var contentType = string.IsNullOrWhiteSpace(payload.Value.ContentType)
                    ? defaultContentType
                    : payload.Value.ContentType;

                string? uploadedEtag = null;
                if (_s3Client is not null)
                {
                    uploadedEtag = await TryPutToS3Async(objectKey, payload.Value.Data, contentType, cancellationToken)
                        .ConfigureAwait(false);
                }

                return new S3CacheResult(
                    new MemoryStream(payload.Value.Data, writable: false),
                    contentType,
                    uploadedEtag,
                    FromCache: false);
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
    /// Fast S3 cache lookup for streaming/range responses. Returns <see langword="null"/>
    /// when S3 is disabled or the object is not cached.
    /// </summary>
    public async Task<S3CacheRangeResult?> TryGetStreamAsync(
        string version,
        string category,
        string key,
        string defaultContentType,
        string? rangeHeader = null,
        CancellationToken cancellationToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        if (_s3Client is null)
            return null;

        var objectKey = BuildObjectKey(version, category, key, track);
        return await TryGetRangeFromS3Async(objectKey, defaultContentType, rangeHeader, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Schedules a deduplicated background task to populate S3 with a seekable stream
    /// (e.g. a full WebM with Cues) without blocking the active HTTP response.
    /// </summary>
    public void EnqueueBackgroundStreamCache(
        string version,
        string category,
        string key,
        string contentType,
        Func<CancellationToken, Task<Stream?>> factory,
        CancellationToken shutdownToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        if (_s3Client is null)
            return;

        var objectKey = BuildObjectKey(version, category, key, track);
        if (!_backgroundFills.TryAdd(objectKey, 0))
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                if (await ExistsInS3Async(objectKey, shutdownToken).ConfigureAwait(false))
                    return;

                var keyLock = AcquireLock(objectKey);
                try
                {
                    await keyLock.Semaphore.WaitAsync(shutdownToken).ConfigureAwait(false);
                    try
                    {
                        if (await ExistsInS3Async(objectKey, shutdownToken).ConfigureAwait(false))
                            return;

                        await using var stream = await factory(shutdownToken).ConfigureAwait(false);
                        if (stream is null)
                            return;

                        if (stream.CanSeek)
                            stream.Position = 0;

                        await TryPutStreamToS3Async(objectKey, stream, contentType, shutdownToken)
                            .ConfigureAwait(false);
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
            catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
            {
                // shutting down
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Background S3 stream cache fill failed for key '{objectKey}'.", objectKey);
            }
            finally
            {
                _backgroundFills.TryRemove(objectKey, out _);
            }
        }, CancellationToken.None);
    }

    /// <summary>
    /// Streaming variant of <see cref="GetOrCreateAsync"/> designed for large media assets (e.g. WebM videos).
    /// Avoids buffering into <c>byte[]</c> in memory, uploads directly from the seekable stream on cache miss,
    /// and forwards HTTP <c>Range</c> headers directly to S3 on cache hit.
    /// </summary>
    public async Task<S3CacheRangeResult?> GetOrCreateStreamAsync(
        string version,
        string category,
        string key,
        string defaultContentType,
        Func<CancellationToken, Task<S3CacheStreamPayload?>> factory,
        string? rangeHeader = null,
        CancellationToken cancellationToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        var objectKey = BuildObjectKey(version, category, key, track);

        if (_s3Client is not null)
        {
            var hit = await TryGetRangeFromS3Async(objectKey, defaultContentType, rangeHeader, cancellationToken)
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
                    var hit = await TryGetRangeFromS3Async(objectKey, defaultContentType, rangeHeader, cancellationToken)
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

                string? uploadedEtag = null;
                if (_s3Client is not null && stream.CanSeek)
                {
                    stream.Position = 0;
                    uploadedEtag = await TryPutStreamToS3Async(objectKey, stream, contentType, cancellationToken)
                        .ConfigureAwait(false);
                    stream.Position = 0;
                }

                return new S3CacheRangeResult(
                    stream,
                    contentType,
                    uploadedEtag,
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

    /// <summary>
    /// Attempts to fetch cached raw bytes from S3 for the selected track.
    /// On cache miss, executes <paramref name="factory"/> under a per-key single-flight lock,
    /// writes the bytes back to S3 when enabled, and returns them.
    /// Gracefully falls back to <paramref name="factory"/> when S3 is disabled or unavailable.
    /// </summary>
    public async Task<byte[]?> GetOrCreateBytesAsync(
        string version,
        string category,
        string key,
        string contentType,
        Func<CancellationToken, Task<byte[]?>> factory,
        CancellationToken cancellationToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        var objectKey = BuildObjectKey(version, category, key, track);

        // Fast path: check S3 before acquiring per-key lock
        if (_s3Client is not null)
        {
            var hit = await TryGetBytesFromS3Async(objectKey, cancellationToken).ConfigureAwait(false);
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
                    var hit = await TryGetBytesFromS3Async(objectKey, cancellationToken).ConfigureAwait(false);
                    if (hit is not null)
                        return hit;
                }

                var data = await factory(cancellationToken).ConfigureAwait(false);
                if (data is null)
                    return null;

                if (_s3Client is not null)
                {
                    await TryPutToS3Async(objectKey, data, contentType, cancellationToken).ConfigureAwait(false);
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
    /// Reads a byte slice <c>[rangeStart, rangeStart + rangeLength)</c> from a cached S3 object.
    /// On cache hit, downloads only the requested byte range from S3 (avoiding fetching the full object).
    /// On cache miss, executes <paramref name="fullObjectFactory"/> under a per-key single-flight lock,
    /// uploads the full seekable stream to S3, and returns only the requested byte slice.
    /// </summary>
    public async Task<byte[]?> GetOrCreateBytesRangeAsync(
        string version,
        string category,
        string key,
        long rangeStart,
        int rangeLength,
        string contentType,
        Func<CancellationToken, Task<Stream?>> fullObjectFactory,
        CancellationToken cancellationToken = default,
        S3CacheTrack track = S3CacheTrack.Versioned)
    {
        if (rangeLength <= 0)
            return [];

        var objectKey = BuildObjectKey(version, category, key, track);
        var rangeEnd = rangeStart + rangeLength - 1;

        // Fast path: check S3 with ByteRange before acquiring per-key lock
        if (_s3Client is not null)
        {
            var hit = await TryGetBytesRangeFromS3Async(objectKey, rangeStart, rangeEnd, cancellationToken)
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
                    var hit = await TryGetBytesRangeFromS3Async(objectKey, rangeStart, rangeEnd, cancellationToken)
                        .ConfigureAwait(false);
                    if (hit is not null)
                        return hit;
                }

                await using var stream = await fullObjectFactory(cancellationToken).ConfigureAwait(false);
                if (stream is null)
                    return null;

                if (_s3Client is not null && stream.CanSeek)
                {
                    stream.Position = 0;
                    await TryPutStreamToS3Async(objectKey, stream, contentType, cancellationToken)
                        .ConfigureAwait(false);
                }

                return await ReadSliceFromStreamAsync(stream, rangeStart, rangeLength, cancellationToken)
                    .ConfigureAwait(false);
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

    private static async Task<byte[]> ReadSliceFromStreamAsync(
        Stream stream,
        long rangeStart,
        int rangeLength,
        CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
            throw new NotSupportedException("Cached chunk stream must be seekable.");

        if (rangeStart >= stream.Length)
            return [];

        var toRead = (int)Math.Min(rangeLength, stream.Length - rangeStart);
        stream.Position = rangeStart;

        var buffer = new byte[toRead];
        var totalRead = 0;
        while (totalRead < toRead)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead, toRead - totalRead), cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
                break;
            totalRead += read;
        }

        if (totalRead == toRead)
            return buffer;

        var trimmed = new byte[totalRead];
        Buffer.BlockCopy(buffer, 0, trimmed, 0, totalRead);
        return trimmed;
    }

    private async Task<byte[]?> TryGetBytesRangeFromS3Async(
        string objectKey,
        long rangeStart,
        long rangeEnd,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _s3Client!.GetObjectAsync(new GetObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                ByteRange = new ByteRange(rangeStart, rangeEnd),
            }, cancellationToken).ConfigureAwait(false);

            var capacity = response.ContentLength is > 0 and <= int.MaxValue
                ? (int)response.ContentLength
                : 0;
            using var ms = capacity > 0 ? new MemoryStream(capacity) : new MemoryStream();
            await response.ResponseStream.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);

            if (ms.TryGetBuffer(out var seg) && seg.Offset == 0 && seg.Array is not null && seg.Count == seg.Array.Length)
                return seg.Array;

            return ms.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound
                                           || string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.Ordinal))
        {
            return null;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable
                                           || string.Equals(ex.ErrorCode, "InvalidRange", StringComparison.Ordinal))
        {
            return [];
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 cache range GET (bytes) failed for key '{objectKey}'; falling back to factory.", objectKey);
            return null;
        }
    }

    private async Task<byte[]?> TryGetBytesFromS3Async(
        string objectKey,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _s3Client!.GetObjectAsync(new GetObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
            }, cancellationToken).ConfigureAwait(false);

            var capacity = response.ContentLength is > 0 and <= int.MaxValue
                ? (int)response.ContentLength
                : 0;
            using var ms = capacity > 0 ? new MemoryStream(capacity) : new MemoryStream();
            await response.ResponseStream.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);

            if (ms.TryGetBuffer(out var seg) && seg.Offset == 0 && seg.Array is not null && seg.Count == seg.Array.Length)
                return seg.Array;

            return ms.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound
                                           || string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.Ordinal))
        {
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 cache GET (bytes) failed for key '{objectKey}'; falling back to factory.", objectKey);
            return null;
        }
    }

    private async Task<S3CacheResult?> TryGetFromS3Async(
        string objectKey,
        string defaultContentType,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _s3Client!.GetObjectAsync(new GetObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
            }, cancellationToken).ConfigureAwait(false);

            var contentType = string.IsNullOrWhiteSpace(response.Headers.ContentType)
                ? defaultContentType
                : response.Headers.ContentType;

            var etag = response.ETag?.Trim('"');
            return new S3CacheResult(
                new S3ObjectResponseStream(response),
                contentType,
                etag,
                FromCache: true);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound
                                           || string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.Ordinal))
        {
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 cache GET failed for key '{objectKey}'; falling back to CDN unpack.", objectKey);
            return null;
        }
    }

    private async Task<S3CacheRangeResult?> TryGetRangeFromS3Async(
        string objectKey,
        string defaultContentType,
        string? rangeHeader,
        CancellationToken cancellationToken)
    {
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

            var response = await _s3Client!.GetObjectAsync(request, cancellationToken).ConfigureAwait(false);

            var contentType = string.IsNullOrWhiteSpace(response.Headers.ContentType)
                ? defaultContentType
                : response.Headers.ContentType;

            var etag = response.ETag?.Trim('"');
            var isPartial = response.HttpStatusCode == HttpStatusCode.PartialContent
                            || !string.IsNullOrWhiteSpace(response.ContentRange);
            return new S3CacheRangeResult(
                new S3ObjectResponseStream(response),
                contentType,
                etag,
                FromCache: true,
                ContentLength: response.ContentLength >= 0 ? response.ContentLength : null,
                ContentRange: response.ContentRange,
                IsPartialContent: isPartial);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound
                                           || string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.Ordinal))
        {
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 cache range GET failed for key '{objectKey}'; falling back to CDN unpack.", objectKey);
            return null;
        }
    }

    private async Task<string?> TryPutStreamToS3Async(
        string objectKey,
        Stream stream,
        string contentType,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _s3Client!.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                InputStream = stream,
                ContentType = contentType,
                AutoCloseStream = false,
            }, cancellationToken).ConfigureAwait(false);

            return response.ETag?.Trim('"');
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 cache stream PUT failed for key '{objectKey}'; serving unpacked CDN result anyway.", objectKey);
            return null;
        }
    }

    private async Task<string?> TryPutToS3Async(
        string objectKey,
        byte[] data,
        string contentType,
        CancellationToken cancellationToken)
    {
        try
        {
            using var uploadStream = new MemoryStream(data, writable: false);
            var response = await _s3Client!.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                InputStream = uploadStream,
                ContentType = contentType,
                AutoCloseStream = false,
            }, cancellationToken).ConfigureAwait(false);

            return response.ETag?.Trim('"');
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 cache PUT failed for key '{objectKey}'; serving unpacked CDN result anyway.", objectKey);
            return null;
        }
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

    public void Dispose()
    {
        _s3Client?.Dispose();
    }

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

    /// <summary>
    /// Wraps <see cref="GetObjectResponse.ResponseStream"/> so that disposing the stream
    /// (when ASP.NET Core finishes writing the HTTP response) also disposes the underlying
    /// <see cref="GetObjectResponse"/> and releases its HTTP connection.
    /// </summary>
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
