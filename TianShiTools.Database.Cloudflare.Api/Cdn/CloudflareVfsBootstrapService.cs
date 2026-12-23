using System.Text.Json;
using BydTools.VFS;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Endfield;
using TianShiTools.Database.Cloudflare.Api.Indexing;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Cloudflare.Api.Streaming;
using TianShiTools.Database.Common.Endfield.GameVersion;

namespace TianShiTools.Database.Cloudflare.Api.Cdn;

public sealed record PreloadSummary(
    string Version,
    bool TablesPreloaded,
    bool BundleIndexesBuilt,
    bool AudioShardsBuilt,
    bool MapBgmPreloaded,
    long ElapsedMilliseconds);

/// <summary>
/// Stateless-friendly, cron-free VFS bootstrapper tailored for Scale-to-Zero Cloudflare Containers.
/// Version checks and periodic preloads are orchestrated externally by Cloudflare Cron Triggers &amp; Workflows
/// via <c>POST /internal/preload</c> rather than an in-process timer loop.
/// </summary>
public sealed class CloudflareVfsBootstrapService(
    GameVersionService versionService,
    IHttpClientFactory httpClientFactory,
    VfsDirectory vfs,
    CloudflareTableService tables,
    CloudflareAudioManager audio,
    StreamingHgmmapIndexer hgmmapIndexer,
    R2StorageService r2,
    ILogger<CloudflareVfsBootstrapService> logger) : IVersionProvider
{
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private readonly SemaphoreSlim _bundleIndexLock = new(1, 1);
    private volatile bool _bundleIndexesReady;

    public string CurrentVersion { get; private set; } = string.Empty;
    public bool IsReady => !string.IsNullOrEmpty(CurrentVersion);

    public async Task EnsureInitializedAsync(CancellationToken cancellationToken = default)
    {
        if (IsReady)
            return;

        await RefreshVersionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> RefreshVersionAsync(CancellationToken cancellationToken = default)
    {
        await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var latestData = await versionService.GetGameLatestDataAsync(cancellationToken).ConfigureAwait(false);
            var extraConfig = await versionService.GetExtraConfigCoreAsync(latestData, cancellationToken).ConfigureAwait(false);
            var latestResources = await versionService.GetLatestResourcesAsync(latestData, extraConfig, cancellationToken).ConfigureAwait(false);
            var latestVersion = latestResources.res_version;

            if (string.Equals(latestVersion, CurrentVersion, StringComparison.Ordinal))
                return CurrentVersion;

            logger.LogInformation("Bootstrapping Cloudflare CDN VFS for version {version}...", latestVersion);
            var client = httpClientFactory.CreateClient(CloudflareCdnVfsFileSource.HttpClientName);
            var parsedIndexes = new List<(EndfieldLatestResource Resource, VfsIndex Index)>(latestResources.resources.Length);

            foreach (var resource in latestResources.resources)
            {
                var manifestUrl = $"{resource.path.TrimEnd('/')}/index_{resource.name}.json";
                var r2Key = r2.BuildVersionedKey(latestVersion, "vfs/index", $"index_{resource.name}.json");

                var manifestBytes = await r2.GetOrCreateBytesAsync(
                    r2Key,
                    "application/json",
                    async ct => await client.GetByteArrayAsync(manifestUrl, ct).ConfigureAwait(false),
                    cancellationToken).ConfigureAwait(false);

                manifestBytes ??= await client.GetByteArrayAsync(manifestUrl, cancellationToken).ConfigureAwait(false);

                await using var ms = new MemoryStream(manifestBytes, writable: false);
                var vfsIndex = await IndexJsonContentDecrypter.Parse(ms, cancellationToken).ConfigureAwait(false);
                parsedIndexes.Add((resource, vfsIndex));
            }

            var fileSource = CloudflareCdnVfsFileSource.FromIndexes(httpClientFactory, latestVersion, parsedIndexes, r2);
            await vfs.InitializeLazyAsync(fileSource, cancellationToken).ConfigureAwait(false);

            _bundleIndexesReady = false;
            _bundleAssetShardsReady = false;
            CurrentVersion = latestVersion;
            logger.LogInformation("Cloudflare CDN VFS ready for version {version} ({blocks} blocks).",
                latestVersion, fileSource.GetBlockHashes().Count);

            return latestVersion;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task EnsureTableReadyAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
    }

    public async Task EnsureVideoReadyAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Video, cancellationToken).ConfigureAwait(false);
    }

    public async Task EnsureBundleBlockReadyAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Bundle, cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> EnsureBundleAssetShardsBuiltAsync(CancellationToken cancellationToken = default)
        => EnsureBundleIndexesCoreAsync(includeDirectoryTrees: false, cancellationToken);

    /// <summary>
    /// Ensures sharded Bundle R2 indexes (<c>v/{version}/vfs/bundle/asset-shards/</c> &amp; trees)
    /// are built using the disk-backed streaming <c>manifest.hgmmap</c> parser without ever loading
    /// <see cref="VfsManifest"/> into managed RAM.
    /// </summary>
    public Task<bool> EnsureBundleShardedIndexesBuiltAsync(CancellationToken cancellationToken = default)
        => EnsureBundleIndexesCoreAsync(includeDirectoryTrees: true, cancellationToken);

    private volatile bool _bundleAssetShardsReady;

    private async Task<bool> EnsureBundleIndexesCoreAsync(bool includeDirectoryTrees, CancellationToken cancellationToken)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        if (includeDirectoryTrees ? _bundleIndexesReady : _bundleAssetShardsReady)
            return true;

        var sentinelKey = includeDirectoryTrees
            ? r2.BuildVersionedKey(CurrentVersion, "vfs/bundle/tree", "_ready.json")
            : r2.BuildVersionedKey(CurrentVersion, "vfs/bundle/asset-shards", "ff.json");
        if (await r2.ExistsAsync(sentinelKey, cancellationToken).ConfigureAwait(false))
        {
            _bundleAssetShardsReady = true;
            if (includeDirectoryTrees) _bundleIndexesReady = true;
            return true;
        }

        await _bundleIndexLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if ((includeDirectoryTrees ? _bundleIndexesReady : _bundleAssetShardsReady)
                || await r2.ExistsAsync(sentinelKey, cancellationToken).ConfigureAwait(false))
            {
                _bundleAssetShardsReady = true;
                if (includeDirectoryTrees) _bundleIndexesReady = true;
                return true;
            }

            var manifestR2Key = r2.BuildVersionedKey(CurrentVersion, "vfs", "manifest.hgmmap");
            var manifestResult = await r2.GetOrCreateStreamAsync(
                manifestR2Key,
                "application/octet-stream",
                async ct =>
                {
                    var manifestBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.BundleManifest, ct).ConfigureAwait(false);
                    if (manifestBlock is null || !manifestBlock.TryGetFile("Data/Bundles/Windows/manifest.hgmmap", out var manifestFile))
                        return null;

                    var spill = r2.CreateSpillStream("tianshi-hgmmap-raw-");
                    try
                    {
                        await using var raw = manifestBlock.OpenVfsExtractStream(in manifestFile);
                        await raw.CopyToAsync(spill, 64 * 1024, ct).ConfigureAwait(false);
                        spill.Position = 0;
                        return new R2StreamPayload(spill, "application/octet-stream");
                    }
                    catch
                    {
                        await spill.DisposeAsync().ConfigureAwait(false);
                        throw;
                    }
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);

            if (manifestResult is null)
                return false;

            await using (manifestResult.Content.ConfigureAwait(false))
            {
                var ok = await hgmmapIndexer.BuildAndUploadFromCompressedStreamAsync(
                    CurrentVersion,
                    manifestResult.Content,
                    uploadDirectoryTrees: includeDirectoryTrees,
                    cancellationToken).ConfigureAwait(false);
                if (ok)
                {
                    _bundleAssetShardsReady = true;
                    if (includeDirectoryTrees) _bundleIndexesReady = true;
                }
                return ok;
            }
        }
        finally
        {
            _bundleIndexLock.Release();
        }
    }

    /// <summary>
    /// Dedicated table-only unpack &amp; full verification endpoint invoked by Cloudflare Queues
    /// (<c>POST /internal/unpack-tables</c>). Protected by R2 distributed lock and version completion flag.
    /// </summary>
    public async Task<object> UnpackAllTablesForLatestVersionAsync(CancellationToken cancellationToken = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var version = await RefreshVersionAsync(cancellationToken).ConfigureAwait(false);
        var alreadyReady = await tables.IsTablesReadyAsync(version, cancellationToken).ConfigureAwait(false);

        if (!alreadyReady)
        {
            await tables.PreloadAllTablesToR2Async(version, cancellationToken).ConfigureAwait(false);
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
        }

        sw.Stop();
        return new
        {
            version,
            alreadyReady,
            tablesReady = true,
            elapsedMilliseconds = sw.ElapsedMilliseconds,
        };
    }

    /// <summary>
    /// Full version preload invoked by Cloudflare Workflows (<c>POST /internal/preload</c>).
    /// Executes sequentially in low-memory phases to stay well below the 1 GiB container RAM ceiling.
    /// </summary>
    public async Task<PreloadSummary> PreloadLatestVersionAsync(CancellationToken cancellationToken = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var version = await RefreshVersionAsync(cancellationToken).ConfigureAwait(false);

        // Phase 1: Disk-backed table preload + I18n shards + AudioDialog shards + D1 NDJSON export
        await tables.PreloadAllTablesToR2Async(version, cancellationToken).ConfigureAwait(false);

        // Phase 2: Disk-backed streaming hgmmap -> Bundle trees + 256 asset shards in R2 (zero VfsManifest in RAM)
        var bundleBuilt = await EnsureBundleShardedIndexesBuiltAsync(cancellationToken).ConfigureAwait(false);

        // Phase 3: Audio PCK sharded hash index -> R2
        await audio.BuildAndUploadAudioShardsAsync(version, cancellationToken).ConfigureAwait(false);

        // Phase 4: Preload default CN Map BGM & Spaceship Music lists -> R2
        var mapBgmBuilt = false;
        if (r2.IsEnabled)
        {
            var maps = await audio.GetMapBgmSummariesAsync(version, "CN", cancellationToken).ConfigureAwait(false);
            await r2.PutBytesAsync(
                r2.BuildVersionedKey(version, "audio", "music/maps-list-CN.json"),
                JsonSerializer.SerializeToUtf8Bytes(maps),
                "application/json",
                cancellationToken).ConfigureAwait(false);

            var spaceship = await audio.GetSpaceshipMusicListAsync(version, "CN", cancellationToken).ConfigureAwait(false);
            await r2.PutBytesAsync(
                r2.BuildVersionedKey(version, "audio", "music/spaceship-list-CN.json"),
                JsonSerializer.SerializeToUtf8Bytes(spaceship),
                "application/json",
                cancellationToken).ConfigureAwait(false);

            mapBgmBuilt = true;
        }

        // Trigger a gentle GC after heavy preload so idle memory drops immediately
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
        sw.Stop();

        return new PreloadSummary(
            Version: version,
            TablesPreloaded: true,
            BundleIndexesBuilt: bundleBuilt,
            AudioShardsBuilt: true,
            MapBgmPreloaded: mapBgmBuilt,
            ElapsedMilliseconds: sw.ElapsedMilliseconds);
    }
}
