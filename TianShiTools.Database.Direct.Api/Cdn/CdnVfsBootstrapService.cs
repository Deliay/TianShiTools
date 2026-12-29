using System.Text.Json;
using BydTools.VFS;
using Cronos;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Direct.Api.Cache;
using TianShiTools.Database.Direct.Api.Endfield;

namespace TianShiTools.Database.Direct.Api.Cdn;

/// <summary>
/// Bootstraps and periodically refreshes VFS, Bundle manifest, and Audio PCK metadata
/// directly from CDN manifests in memory without storing any game files on local disk.
/// Uses lazy on-demand loading so startup only fetches game version and CDN index manifests.
/// </summary>
public sealed partial class CdnVfsBootstrapService(
    GameVersionService versionService,
    IHttpClientFactory httpClientFactory,
    VfsDirectory vfs,
    DirectTableService tables,
    DirectAudioManager audio,
    S3CacheService s3Cache,
    ILogger<CdnVfsBootstrapService> logger,
    IHostApplicationLifetime appLifetime) : IVersionProvider
{
    private sealed class LazyLoadState(string version)
    {
        public string Version { get; } = version;
        public SemaphoreSlim BundleManifestLock { get; } = new(1, 1);
        public SemaphoreSlim AudioLock { get; } = new(1, 1);
        public volatile bool BundleManifestReady;
        public volatile bool AudioReady;
    }

    private static readonly CronExpression CronExpr = CronExpression.Parse("0 * * * *");
    private readonly SemaphoreSlim _updateLock = new(1, 1);
    private LazyLoadState? _lazyState;
    private CancellationTokenSource? _tablePreloadCts;

    public static DateTimeOffset NextCheckUpdate =>
        CronExpr.GetNextOccurrence(DateTimeOffset.UtcNow, TimeZoneInfo.Utc)
        ?? throw new InvalidOperationException("Cron expression is invalid");

    public string CurrentVersion { get; private set; } = string.Empty;
    public bool IsReady => !string.IsNullOrEmpty(CurrentVersion);

    private static bool IsUpdateDisabled =>
        Environment.GetEnvironmentVariable("TIANSHITOOLS_DISABLE_UPDATE") is { Length: > 0 };

    private bool IsTablePreloadEnabled
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("TIANSHITOOLS_PRELOAD_TABLES");
            if (!string.IsNullOrWhiteSpace(env))
            {
                return env.Equals("true", StringComparison.OrdinalIgnoreCase)
                       || env.Equals("1", StringComparison.Ordinal)
                       || env.Equals("yes", StringComparison.OrdinalIgnoreCase)
                       || env.Equals("on", StringComparison.OrdinalIgnoreCase);
            }

            return s3Cache.Options.PreloadTables;
        }
    }

    public async Task PrepareAsync(CancellationToken cancellationToken = default)
    {
        await CheckUpdateAsync(isInitialBootstrap: true, cancellationToken).ConfigureAwait(false);

        if (!IsUpdateDisabled)
        {
            RunPeriodicUpdateCheckTask(cancellationToken);
        }
        else
        {
            logger.LogInformation("Periodic update checks disabled via TIANSHITOOLS_DISABLE_UPDATE.");
        }
    }

    /// <summary>
    /// Ensures the <see cref="EVFSBlockType.Table"/> VFS block is loaded on demand.
    /// </summary>
    public async Task EnsureTableReadyAsync(CancellationToken cancellationToken = default)
    {
        await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures the <see cref="EVFSBlockType.Video"/> VFS block is loaded on demand.
    /// </summary>
    public async Task EnsureVideoReadyAsync(CancellationToken cancellationToken = default)
    {
        await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Video, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures the Bundle manifest (<c>manifest.hgmmap</c>) is hydrated on demand.
    /// Checks S3 first (<c>{version}/vfs/manifest.hgmmap</c>) so warm cache hits avoid downloading any <c>.blc</c> files.
    /// </summary>
    public async Task EnsureBundleManifestReadyAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var state = Volatile.Read(ref _lazyState);
            if (state is null || state.BundleManifestReady)
                return;

            await state.BundleManifestLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (state.BundleManifestReady)
                    return;

                if (!ReferenceEquals(Volatile.Read(ref _lazyState), state))
                    continue;

                var compressedBytes = await s3Cache.GetOrCreateBytesAsync(
                    state.Version,
                    category: "vfs",
                    key: "manifest.hgmmap",
                    contentType: "application/octet-stream",
                    factory: async ct =>
                    {
                        logger.LogInformation("Fetching raw manifest.hgmmap from CDN for version {version}...", state.Version);
                        using var _ = CdnVfsFileSource.BeginIndexChunkCacheScope();
                        return await vfs.ReadRawBundleManifestBytesAsync(ct).ConfigureAwait(false);
                    },
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                if (compressedBytes is not null)
                {
                    await vfs.InitializeBundleFromManifestBytesAsync(compressedBytes, cancellationToken)
                        .ConfigureAwait(false);
                }

                state.BundleManifestReady = true;
                return;
            }
            finally
            {
                state.BundleManifestLock.Release();
            }
        }
    }

    /// <summary>
    /// Ensures both the Bundle manifest and the <see cref="EVFSBlockType.Bundle"/> VFS block are loaded on demand.
    /// </summary>
    public async Task EnsureBundleReadyAsync(CancellationToken cancellationToken = default)
    {
        await Task.WhenAll(
            EnsureBundleManifestReadyAsync(cancellationToken),
            vfs.EnsureBlockLoadedAsync(EVFSBlockType.Bundle, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures the Audio PCK header index is hydrated on demand.
    /// Checks S3 first (<c>{version}/audio/pck-index.json</c>) so warm cache hits avoid downloading any audio <c>.blc</c> or <c>.pck</c> files.
    /// </summary>
    public async Task EnsureAudioReadyAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var state = Volatile.Read(ref _lazyState);
            if (state is null || state.AudioReady)
                return;

            await state.AudioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (state.AudioReady)
                    return;

                if (!ReferenceEquals(Volatile.Read(ref _lazyState), state))
                    continue;

                var hydratedFromFactory = false;
                var indexBytes = await s3Cache.GetOrCreateBytesAsync(
                    state.Version,
                    category: "audio",
                    key: "pck-index.json",
                    contentType: "application/json",
                    factory: async ct =>
                    {
                        logger.LogInformation("Building Audio PCK index from CDN for version {version}...", state.Version);
                        using var _ = CdnVfsFileSource.BeginIndexChunkCacheScope();
                        await audio.InitializeAsync(ct).ConfigureAwait(false);
                        hydratedFromFactory = true;
                        return s3Cache.IsEnabled ? audio.SerializeIndex() : [];
                    },
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                if (!hydratedFromFactory)
                {
                    if (indexBytes is null || !audio.TryHydrateFromJson(indexBytes))
                    {
                        logger.LogWarning("Cached audio PCK index for version {version} was invalid; rebuilding from CDN.", state.Version);
                        using var _ = CdnVfsFileSource.BeginIndexChunkCacheScope();
                        await audio.InitializeAsync(cancellationToken).ConfigureAwait(false);
                    }
                }

                state.AudioReady = true;
                return;
            }
            finally
            {
                state.AudioLock.Release();
            }
        }
    }

    public async Task CheckUpdateAsync(bool isInitialBootstrap = false, CancellationToken cancellationToken = default)
    {
        await _updateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!isInitialBootstrap && IsUpdateDisabled)
            {
                return;
            }

            var latestData = await versionService.GetGameLatestDataAsync(cancellationToken).ConfigureAwait(false);
            var extraConfig = await versionService.GetExtraConfigCoreAsync(latestData, cancellationToken).ConfigureAwait(false);
            var latestResources = await versionService.GetLatestResourcesAsync(latestData, extraConfig, cancellationToken).ConfigureAwait(false);
            var latestVersion = latestResources.res_version;

            if (string.Equals(latestVersion, CurrentVersion, StringComparison.Ordinal))
            {
                logger.LogInformation("No CDN resource update available (version: {version})", CurrentVersion);
                return;
            }

            LogUpdateAvailable(CurrentVersion, latestVersion);

            var client = httpClientFactory.CreateClient(CdnVfsFileSource.HttpClientName);
            var parsedIndexes = new List<(EndfieldLatestResource Resource, VfsIndex Index)>(latestResources.resources.Length);

            foreach (var resource in latestResources.resources)
            {
                var manifestUrl = $"{resource.path.TrimEnd('/')}/index_{resource.name}.json";
                var manifestBytes = await s3Cache.GetOrCreateBytesAsync(
                    latestVersion,
                    category: "vfs/index",
                    key: $"index_{resource.name}.json",
                    contentType: "application/json",
                    factory: async ct =>
                    {
                        logger.LogInformation("Fetching CDN manifest '{name}' (version: {version}) from {url}",
                            resource.name, resource.version, manifestUrl);
                        return await client.GetByteArrayAsync(manifestUrl, ct).ConfigureAwait(false);
                    },
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                manifestBytes ??= await client.GetByteArrayAsync(manifestUrl, cancellationToken).ConfigureAwait(false);

                await using var manifestStream = new MemoryStream(manifestBytes, writable: false);
                var vfsIndex = await IndexJsonContentDecrypter.Parse(manifestStream, cancellationToken).ConfigureAwait(false);
                logger.LogInformation("Parsed CDN manifest '{name}' with {count} files", resource.name, vfsIndex.files.Count);
                parsedIndexes.Add((resource, vfsIndex));
            }

            var cdnFileSource = CdnVfsFileSource.FromIndexes(httpClientFactory, latestVersion, parsedIndexes, s3Cache);

            logger.LogInformation("Initializing VFS directory lazily from CDN ({blocks} blocks available)...",
                cdnFileSource.GetBlockHashes().Count);
            await vfs.InitializeLazyAsync(cdnFileSource, cancellationToken).ConfigureAwait(false);
            tables.Reset();
            audio.Reset();

            Volatile.Write(ref _lazyState, new LazyLoadState(latestVersion));
            CurrentVersion = latestVersion;
            logger.LogInformation("CDN VFS lazy bootstrap complete for version {version}", CurrentVersion);

            if (IsTablePreloadEnabled)
            {
                StartBackgroundTablePreload(latestVersion);
            }
        }
        finally
        {
            _updateLock.Release();
        }
    }

    private void StartBackgroundTablePreload(string version)
    {
        if (!s3Cache.IsEnabled)
        {
            logger.LogInformation("TIANSHITOOLS_PRELOAD_TABLES is enabled, but S3 cache is disabled; skipping preload for version {version}.", version);
            return;
        }

        var newCts = CancellationTokenSource.CreateLinkedTokenSource(appLifetime.ApplicationStopping);
        var previousCts = Interlocked.Exchange(ref _tablePreloadCts, newCts);
        if (previousCts is not null)
        {
            try { previousCts.Cancel(); } catch { /* ignore */ }
            previousCts.Dispose();
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await PreloadVersionAssetsAsync(version, newCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                logger.LogInformation("S3 preload for version {version} was cancelled.", version);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "S3 preload for version {version} failed.", version);
            }
        }, CancellationToken.None);
    }

    private async Task PreloadVersionAssetsAsync(string version, CancellationToken cancellationToken)
    {
        logger.LogInformation("Starting full S3 preload (tables, hgmmap, audio, /audios/music/maps) for version {version}...", version);

        // 1. Preload tables (full .blc + .chk download), bundle manifest (hgmmap), and audio PCK index in parallel
        await Task.WhenAll(
            tables.PreloadAllTablesToS3Async(version, cancellationToken),
            PreloadBundleManifestAsync(version, cancellationToken),
            PreloadAudioIndexAsync(version, cancellationToken)).ConfigureAwait(false);

        // 2. Preload /audios/music/maps (default CN) after both tables and audio index are ready
        await PreloadMapBgmAsync(version, cancellationToken).ConfigureAwait(false);

        logger.LogInformation("Completed full S3 preload for version {version}.", version);
    }

    private async Task PreloadBundleManifestAsync(string version, CancellationToken cancellationToken)
    {
        try
        {
            await EnsureBundleManifestReadyAsync(cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Preloaded bundle manifest (hgmmap) to S3 for version {version}.", version);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to preload bundle manifest (hgmmap) for version {version}.", version);
        }
    }

    private async Task PreloadAudioIndexAsync(string version, CancellationToken cancellationToken)
    {
        try
        {
            await EnsureAudioReadyAsync(cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Preloaded audio PCK index to S3 for version {version}.", version);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to preload audio PCK index for version {version}.", version);
        }
    }

    private async Task PreloadMapBgmAsync(string version, CancellationToken cancellationToken)
    {
        try
        {
            const string defaultLocale = "CN";
            await EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
            await EnsureAudioReadyAsync(cancellationToken).ConfigureAwait(false);

            var uploaded = await s3Cache.EnsureCachedAsync(
                version,
                category: "audio",
                key: $"music/maps-list-{defaultLocale}.json",
                contentType: "application/json",
                factory: async ct =>
                {
                    using var _ = CdnVfsFileSource.BeginIndexChunkCacheScope();
                    var list = await audio.GetMapBgmSummariesAsync(defaultLocale, ct).ConfigureAwait(false);
                    return JsonSerializer.SerializeToUtf8Bytes(list);
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);

            logger.LogInformation(
                "Preload /audios/music/maps ({locale}) for version {version}: {status}.",
                defaultLocale, version, uploaded ? "uploaded" : "already cached");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to preload /audios/music/maps for version {version}.", version);
        }
    }

    private async Task UpdatePeriodicTask(CancellationToken cancellationToken)
    {
        var target = NextCheckUpdate;

        while (!cancellationToken.IsCancellationRequested)
        {
            if (target <= DateTimeOffset.UtcNow)
            {
                target = NextCheckUpdate;
            }

            if (target > DateTimeOffset.UtcNow)
            {
                LogNextCheckUpdate(target);
                await Task.Delay(target - DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
            }

            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
                for (var checkTimes = 0; checkTimes < 20; checkTimes++)
                {
                    await CheckUpdateAsync(isInitialBootstrap: false, cancellationToken).ConfigureAwait(false);
                    if (!await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                        break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Periodic CDN update check failed");
            }

            target = NextCheckUpdate;
        }
    }

    public void RunPeriodicUpdateCheckTask(CancellationToken cancellationToken = default)
    {
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, appLifetime.ApplicationStopping);
        _ = UpdatePeriodicTask(linkedCts.Token).ContinueWith(_ => linkedCts.Dispose(), TaskScheduler.Default);
    }

    [LoggerMessage(LogLevel.Information, "CDN resource update available from '{current}' to '{latest}'")]
    partial void LogUpdateAvailable(string current, string latest);

    [LoggerMessage(LogLevel.Information, "Next CDN update check at: {time} UTC+0")]
    partial void LogNextCheckUpdate(DateTimeOffset time);
}
