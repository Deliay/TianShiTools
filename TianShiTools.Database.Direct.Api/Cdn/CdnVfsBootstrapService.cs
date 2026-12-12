using Cronos;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Direct.Api.Endfield;

namespace TianShiTools.Database.Direct.Api.Cdn;

/// <summary>
/// Bootstraps and periodically refreshes VFS, Bundle manifest, and Audio PCK metadata
/// directly from CDN manifests in memory without storing any game files on local disk.
/// </summary>
public sealed partial class CdnVfsBootstrapService(
    GameVersionService versionService,
    IHttpClientFactory httpClientFactory,
    VfsDirectory vfs,
    DirectAudioManager audio,
    ILogger<CdnVfsBootstrapService> logger,
    IHostApplicationLifetime appLifetime) : IVersionProvider
{
    private static readonly CronExpression CronExpr = CronExpression.Parse("0 * * * *");
    private readonly SemaphoreSlim _updateLock = new(1, 1);

    public static DateTimeOffset NextCheckUpdate =>
        CronExpr.GetNextOccurrence(DateTimeOffset.UtcNow, TimeZoneInfo.Utc)
        ?? throw new InvalidOperationException("Cron expression is invalid");

    public string CurrentVersion { get; private set; } = string.Empty;
    public bool IsReady => !string.IsNullOrEmpty(CurrentVersion);

    private static bool IsUpdateDisabled =>
        Environment.GetEnvironmentVariable("TIANSHITOOLS_DISABLE_UPDATE") is { Length: > 0 };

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
                logger.LogInformation("Fetching CDN manifest '{name}' (version: {version}) from {url}",
                    resource.name, resource.version, manifestUrl);

                await using var manifestStream = await client.GetStreamAsync(manifestUrl, cancellationToken).ConfigureAwait(false);
                var vfsIndex = await IndexJsonContentDecrypter.Parse(manifestStream, cancellationToken).ConfigureAwait(false);
                logger.LogInformation("Parsed CDN manifest '{name}' with {count} files", resource.name, vfsIndex.files.Count);
                parsedIndexes.Add((resource, vfsIndex));
            }

            var cdnFileSource = CdnVfsFileSource.FromIndexes(httpClientFactory, latestVersion, parsedIndexes);

            logger.LogInformation("Initializing VFS directory from CDN ({blocks} blocks)...", cdnFileSource.GetBlockHashes().Count);
            await vfs.InitializeAsync(cdnFileSource, cancellationToken).ConfigureAwait(false);

            logger.LogInformation("Initializing Bundle manifest from CDN...");
            await vfs.InitializeBundleAsync(cancellationToken).ConfigureAwait(false);

            logger.LogInformation("Initializing Audio PCK index from CDN...");
            await audio.InitializeAsync(cancellationToken).ConfigureAwait(false);

            CurrentVersion = latestVersion;
            logger.LogInformation("CDN VFS bootstrap complete for version {version}", CurrentVersion);
        }
        finally
        {
            _updateLock.Release();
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
