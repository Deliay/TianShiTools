using System.Text.Json;

namespace TianShiTools.Database.Cloudflare.Api.Storage;

/// <summary>
/// Multi-container distributed lease lock backed by Cloudflare R2 S3 conditional writes
/// (<c>If-None-Match: *</c> for atomic acquisition, <c>If-Match: &lt;etag&gt;</c> for lease renewal and stale-lock takeover).
/// </summary>
public sealed class R2DistributedLock : IAsyncDisposable
{
    private sealed record LockPayload(string OwnerId, DateTimeOffset AcquiredAtUtc, DateTimeOffset ExpiresAtUtc);

    private readonly R2StorageService _r2;
    private readonly string _lockKey;
    private readonly string _ownerId;
    private readonly TimeSpan _leaseDuration;
    private readonly TimeSpan _renewInterval;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _heartbeatCts = new();
    private readonly Task _heartbeatTask;

    private string? _currentETag;
    private volatile bool _leaseLost;
    private int _disposed;

    private R2DistributedLock(
        R2StorageService r2,
        string lockKey,
        string ownerId,
        string initialETag,
        TimeSpan leaseDuration,
        TimeSpan renewInterval,
        ILogger logger)
    {
        _r2 = r2;
        _lockKey = lockKey;
        _ownerId = ownerId;
        _currentETag = initialETag;
        _leaseDuration = leaseDuration;
        _renewInterval = renewInterval;
        _logger = logger;
        _heartbeatTask = RunHeartbeatLoopAsync(_heartbeatCts.Token);
    }

    /// <summary>
    /// True if lease renewal failed because another container took over an expired lock.
    /// </summary>
    public bool IsLeaseLost => _leaseLost;

    /// <summary>
    /// Attempts to acquire the distributed lock for <paramref name="lockKey"/>, waiting while another
    /// container holds an active lease. Returns <c>null</c> if <paramref name="isCompletedCheck"/>
    /// reports that the guarded work has already been completed by another container (or if R2 is disabled).
    /// </summary>
    public static async Task<R2DistributedLock?> AcquireOrWaitAsync(
        R2StorageService r2,
        string lockKey,
        Func<CancellationToken, Task<bool>> isCompletedCheck,
        ILogger logger,
        TimeSpan? leaseDuration = null,
        TimeSpan? renewInterval = null,
        TimeSpan? maxWait = null,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return null;

        var lease = leaseDuration ?? TimeSpan.FromSeconds(120);
        var renew = renewInterval ?? TimeSpan.FromSeconds(30);
        var waitLimit = maxWait ?? TimeSpan.FromMinutes(10);
        var deadline = DateTimeOffset.UtcNow + waitLimit;
        var ownerId = $"{Environment.MachineName}-{Guid.NewGuid():N}";

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await isCompletedCheck(cancellationToken).ConfigureAwait(false))
                return null;

            var now = DateTimeOffset.UtcNow;
            var payload = CreatePayloadBytes(ownerId, now, now + lease);

            // 1. Atomic create-if-not-exists (If-None-Match: *)
            var etag = await r2.TryPutBytesIfNotExistsAsync(lockKey, payload, "application/json", cancellationToken)
                .ConfigureAwait(false);
            if (!string.IsNullOrEmpty(etag))
            {
                logger.LogInformation("Acquired R2 distributed lock '{lockKey}' (owner={ownerId}, lease={leaseSec}s).",
                    lockKey, ownerId, lease.TotalSeconds);
                return new R2DistributedLock(r2, lockKey, ownerId, etag, lease, renew, logger);
            }

            // 2. Lock already exists: inspect current holder & expiration
            var existing = await r2.TryGetBytesWithETagAsync(lockKey, cancellationToken).ConfigureAwait(false);
            if (existing is null)
            {
                // Released just now; loop immediately to re-check completion sentinel & re-acquire
                continue;
            }

            LockPayload? holder = null;
            try
            {
                holder = JsonSerializer.Deserialize<LockPayload>(existing.Value.Data);
            }
            catch
            {
                // Malformed lock payload -> treat as expired so it can be atomically replaced
            }

            var isExpired = holder is null || DateTimeOffset.UtcNow >= holder.ExpiresAtUtc;
            if (isExpired && !string.IsNullOrEmpty(existing.Value.ETag))
            {
                // 3. Atomic compare-and-swap takeover of expired lock (If-Match: existingETag)
                var takeoverNow = DateTimeOffset.UtcNow;
                var takeoverPayload = CreatePayloadBytes(ownerId, takeoverNow, takeoverNow + lease);
                var newEtag = await r2.TryPutBytesIfMatchAsync(
                    lockKey,
                    takeoverPayload,
                    "application/json",
                    existing.Value.ETag!,
                    cancellationToken).ConfigureAwait(false);

                if (!string.IsNullOrEmpty(newEtag))
                {
                    logger.LogWarning(
                        "Took over expired R2 distributed lock '{lockKey}' from previous owner '{prevOwner}' (newOwner={ownerId}).",
                        lockKey, holder?.OwnerId ?? "(unknown)", ownerId);
                    return new R2DistributedLock(r2, lockKey, ownerId, newEtag, lease, renew, logger);
                }

                // Lost takeover race to another container; loop to wait/check sentinel
                continue;
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException(
                    $"Timed out after {waitLimit.TotalSeconds:F0}s waiting for R2 distributed lock '{lockKey}' held by '{holder?.OwnerId ?? "unknown"}'.");
            }

            logger.LogDebug(
                "Waiting for R2 distributed lock '{lockKey}' held by '{holder}' (expires {expires:O})...",
                lockKey, holder?.OwnerId ?? "unknown", holder?.ExpiresAtUtc);

            var delayMs = 1500 + Random.Shared.Next(0, 500);
            await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RunHeartbeatLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_renewInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                var etag = Volatile.Read(ref _currentETag);
                if (string.IsNullOrEmpty(etag))
                    return;

                var now = DateTimeOffset.UtcNow;
                var payload = CreatePayloadBytes(_ownerId, now, now + _leaseDuration);
                var renewedETag = await _r2.TryPutBytesIfMatchAsync(
                    _lockKey,
                    payload,
                    "application/json",
                    etag,
                    ct).ConfigureAwait(false);

                if (!string.IsNullOrEmpty(renewedETag))
                {
                    Volatile.Write(ref _currentETag, renewedETag);
                }
                else
                {
                    _leaseLost = true;
                    _logger.LogWarning("Lost R2 distributed lock '{lockKey}' during heartbeat renewal (owner={ownerId}).",
                        _lockKey, _ownerId);
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown on dispose
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "R2 distributed lock heartbeat error for '{lockKey}'.", _lockKey);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        await _heartbeatCts.CancelAsync().ConfigureAwait(false);
        try
        {
            await _heartbeatTask.ConfigureAwait(false);
        }
        catch
        {
            // ignore cancellation/errors during shutdown
        }
        finally
        {
            _heartbeatCts.Dispose();
        }

        if (!_leaseLost)
        {
            await _r2.DeleteObjectAsync(_lockKey, CancellationToken.None).ConfigureAwait(false);
            _logger.LogInformation("Released R2 distributed lock '{lockKey}' (owner={ownerId}).", _lockKey, _ownerId);
        }
    }

    private static byte[] CreatePayloadBytes(string ownerId, DateTimeOffset acquiredAtUtc, DateTimeOffset expiresAtUtc)
        => JsonSerializer.SerializeToUtf8Bytes(new LockPayload(ownerId, acquiredAtUtc, expiresAtUtc));
}
