using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BydTools.Utils.Crypto;
using BydTools.VFS;
using BydTools.VFS.SparkBuffer;
using Microsoft.Win32.SafeHandles;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Indexing;
using TianShiTools.Database.Cloudflare.Api.Storage;

namespace TianShiTools.Database.Cloudflare.Api.Streaming;

/// <summary>
/// Low-memory, streaming DataTable &amp; I18n service designed for 1 GiB Cloudflare Containers:
/// - Zero in-process <c>IMemoryCache</c> or <c>OutputCache</c>
/// - Disk-backed <c>.chk</c> preloading (streams chunk to <c>/tmp</c>, unpacks via <see cref="RandomAccess"/>, deletes temp file)
/// - Sharded I18n storage in R2 for O(1) edge/container lookup
/// - Pure <see cref="Utf8JsonReader"/> streaming for keys, single items, briefs, translation dicts, and regex search.
/// </summary>
public sealed class CloudflareTableService(
    VfsDirectory vfs,
    R2StorageService r2,
    ShardedIndexService shardedIndex,
    SearchIndexExporter searchIndexExporter,
    ILogger<CloudflareTableService> logger)
{
    private const string TableCfgPrefix = "Data/TableCfg/";
    private const string I18nTablePrefix = "Data/TableCfg/I18nTextTable_";
    private const string I18nTableNamePrefix = "I18nTextTable_";
    public const string TableReadyFileName = "_ready.json";
    private const string TablePreloadLockFileName = "_preload.lock";

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _preloadLocalLock = new(1, 1);
    private volatile string _preloadedVersion = string.Empty;

    public string GetTableReadyKey(string version)
        => r2.BuildVersionedKey(version, "table", TableReadyFileName);

    public async Task<bool> IsTablesReadyAsync(string version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(version))
            return false;
        if (!r2.IsEnabled)
            return true;
        if (string.Equals(_preloadedVersion, version, StringComparison.Ordinal))
            return true;

        var ready = await r2.ExistsAsync(GetTableReadyKey(version), cancellationToken).ConfigureAwait(false);
        if (ready)
            _preloadedVersion = version;
        return ready;
    }

    public async ValueTask<string[]?> GetAllTableNamesAsync(CancellationToken cancellationToken = default)
    {
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null) return null;

        return tableBlock.Files
            .Select(static f => Path.GetFileNameWithoutExtension(f))
            .OrderBy(static n => n, StringComparer.Ordinal)
            .ToArray();
    }

    public async ValueTask<string[]?> GetDataTableNamesAsync(CancellationToken cancellationToken = default)
    {
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null) return null;

        return tableBlock.Files
            .Where(static f => f.StartsWith(TableCfgPrefix, StringComparison.Ordinal)
                               && !f.StartsWith(I18nTablePrefix, StringComparison.Ordinal))
            .Select(static f => Path.GetFileNameWithoutExtension(f))
            .OrderBy(static n => n, StringComparer.Ordinal)
            .ToArray();
    }

    public async ValueTask<string[]?> GetI18nLocalesAsync(CancellationToken cancellationToken = default)
    {
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null) return null;

        return tableBlock.Files
            .Where(static f => f.StartsWith(I18nTablePrefix, StringComparison.Ordinal))
            .Select(static f => Path.GetFileNameWithoutExtension(f)[I18nTableNamePrefix.Length..])
            .OrderBy(static l => l, StringComparer.Ordinal)
            .ToArray();
    }

    public async ValueTask<bool> HasTableAsync(string tableName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName)) return false;
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        return tableBlock is not null && tableBlock.TryGetFile($"{TableCfgPrefix}{tableName}.bytes", out _);
    }

    public ValueTask<bool> HasLocaleAsync(string locale, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(locale)
            ? ValueTask.FromResult(false)
            : HasTableAsync($"{I18nTableNamePrefix}{locale}", cancellationToken);

    /// <summary>
    /// Gets the full table as a stream strictly from R2 versioned track (<c>v/{version}/table/{table}.json</c>).
    /// Dynamic on-demand unpacking from CDN is intentionally disabled; tables must be unpacked in bulk
    /// via <see cref="PreloadAllTablesToR2Async"/>.
    /// </summary>
    public async Task<R2StreamResult?> GetFullTableStreamAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return null;

        if (r2.IsEnabled)
        {
            var objectKey = r2.BuildVersionedKey(version, "table", $"{tableName}.json");
            return await r2.TryGetStreamAsync(objectKey, "application/json", cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        // Local dev fallback when R2 is disabled
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null || !tableBlock.TryGetFile($"{TableCfgPrefix}{tableName}.bytes", out var vfsFile))
            return null;

        var spill = r2.CreateSpillStream("tianshi-tbl-");
        try
        {
            await tableBlock.ExtractAsSparkBufferToStreamAsync(vfsFile, spill, cancellationToken).ConfigureAwait(false);
            spill.Position = 0;
            return new R2StreamResult(spill, "application/json", null, FromCache: false, ContentLength: spill.Length);
        }
        catch
        {
            await spill.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<R2StreamResult?> GetTableKeysStreamAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return null;

        var objectKey = r2.BuildVersionedKey(version, "table", $"{tableName}_keys.json");
        return await r2.GetOrCreateStreamAsync(
            objectKey,
            "application/json",
            async ct =>
            {
                var full = await GetFullTableStreamAsync(version, tableName, ct).ConfigureAwait(false);
                if (full is null) return null;

                var spill = r2.CreateSpillStream("tianshi-keys-");
                try
                {
                    await using (full.Content.ConfigureAwait(false))
                    {
                        var ok = await StreamingJsonProcessor.ExtractTopLevelKeysAsync(full.Content, spill, ct)
                            .ConfigureAwait(false);
                        if (!ok)
                        {
                            await spill.DisposeAsync().ConfigureAwait(false);
                            return null;
                        }
                    }

                    spill.Position = 0;
                    return new R2StreamPayload(spill, "application/json");
                }
                catch
                {
                    await spill.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<R2StreamResult?> GetTableBriefStreamAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (tableName is not ("CharacterTable" or "WeaponBasicTable" or "ItemTable"))
            return null;

        var objectKey = r2.BuildVersionedKey(version, "table", $"{tableName}_brief.json");
        return await r2.GetOrCreateStreamAsync(
            objectKey,
            "application/json",
            async ct =>
            {
                var full = await GetFullTableStreamAsync(version, tableName, ct).ConfigureAwait(false);
                if (full is null) return null;

                var spill = r2.CreateSpillStream("tianshi-brief-");
                try
                {
                    await using (full.Content.ConfigureAwait(false))
                    {
                        var ok = await StreamingJsonProcessor.ExtractBriefListAsync(full.Content, tableName, spill, ct)
                            .ConfigureAwait(false);
                        if (!ok)
                        {
                            await spill.DisposeAsync().ConfigureAwait(false);
                            return null;
                        }
                    }

                    spill.Position = 0;
                    return new R2StreamPayload(spill, "application/json");
                }
                catch
                {
                    await spill.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<R2StreamResult?> GetTableKeyStreamAsync(
        string version,
        string tableName,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(key))
            return null;

        var objectKey = r2.BuildVersionedKey(version, "table", $"item/{tableName}/{key}.json");
        return await r2.GetOrCreateStreamAsync(
            objectKey,
            "application/json",
            async ct =>
            {
                var full = await GetFullTableStreamAsync(version, tableName, ct).ConfigureAwait(false);
                if (full is null) return null;

                var spill = r2.CreateSpillStream("tianshi-item-");
                try
                {
                    await using (full.Content.ConfigureAwait(false))
                    {
                        var found = await StreamingJsonProcessor.ExtractTopLevelPropertyAsync(full.Content, key, spill, ct)
                            .ConfigureAwait(false);
                        if (!found)
                        {
                            await spill.DisposeAsync().ConfigureAwait(false);
                            return null;
                        }
                    }

                    spill.Position = 0;
                    return new R2StreamPayload(spill, "application/json");
                }
                catch
                {
                    await spill.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Resolves a single i18n text entry via R2 sharded index first (no full-table load);
    /// falls back to streaming extraction from <c>I18nTextTable_{locale}.json</c> if shards haven't been built yet.
    /// </summary>
    public async Task<string?> GetI18nKeyAsync(
        string version,
        string locale,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(locale) || string.IsNullOrWhiteSpace(key))
            return null;

        var fromShard = await shardedIndex.TryGetI18nKeyFromShardAsync(version, locale, key, cancellationToken)
            .ConfigureAwait(false);
        if (fromShard is not null)
            return fromShard;

        var full = await GetFullTableStreamAsync(version, $"{I18nTableNamePrefix}{locale}", cancellationToken)
            .ConfigureAwait(false);
        if (full is null)
            return null;

        await using (full.Content.ConfigureAwait(false))
        {
            using var ms = new MemoryStream();
            var found = await StreamingJsonProcessor.ExtractTopLevelPropertyAsync(full.Content, key, ms, cancellationToken)
                .ConfigureAwait(false);
            if (!found) return null;
            ms.Position = 0;
            using var doc = await JsonDocument.ParseAsync(ms, cancellationToken: cancellationToken).ConfigureAwait(false);
            return doc.RootElement.ValueKind == JsonValueKind.String
                ? doc.RootElement.GetString()
                : doc.RootElement.ToString();
        }
    }

    public async Task<R2StreamResult?> GetTableAllTranslateDictStreamAsync(
        string version,
        string locale,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(locale) || string.IsNullOrWhiteSpace(tableName))
            return null;

        var objectKey = r2.BuildVersionedKey(version, "i18n", $"dict/{locale}/{tableName}.json");
        return await r2.GetOrCreateStreamAsync(
            objectKey,
            "application/json",
            async ct =>
            {
                var full = await GetFullTableStreamAsync(version, tableName, ct).ConfigureAwait(false);
                if (full is null) return null;

                HashSet<long> refIds;
                await using (full.Content.ConfigureAwait(false))
                {
                    refIds = await StreamingJsonProcessor.CollectI18nRefIdsAsync(full.Content, ct)
                        .ConfigureAwait(false);
                }

                var dict = await ResolveI18nIdsAsync(version, locale, refIds, ct).ConfigureAwait(false);
                var spill = r2.CreateSpillStream("tianshi-dict-");
                await JsonSerializer.SerializeAsync(spill, dict, cancellationToken: ct).ConfigureAwait(false);
                spill.Position = 0;
                return new R2StreamPayload(spill, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<R2StreamResult?> GetTableKeyTranslateDictStreamAsync(
        string version,
        string locale,
        string tableName,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(locale) || string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(key))
            return null;

        var objectKey = r2.BuildVersionedKey(version, "i18n", $"dict/{locale}/{tableName}/{key}.json");
        return await r2.GetOrCreateStreamAsync(
            objectKey,
            "application/json",
            async ct =>
            {
                var entry = await GetTableKeyStreamAsync(version, tableName, key, ct).ConfigureAwait(false);
                if (entry is null) return null;

                HashSet<long> refIds;
                await using (entry.Content.ConfigureAwait(false))
                {
                    refIds = await StreamingJsonProcessor.CollectI18nRefIdsAsync(entry.Content, ct)
                        .ConfigureAwait(false);
                }

                var dict = await ResolveI18nIdsAsync(version, locale, refIds, ct).ConfigureAwait(false);
                var spill = r2.CreateSpillStream("tianshi-dict-item-");
                await JsonSerializer.SerializeAsync(spill, dict, cancellationToken: ct).ConfigureAwait(false);
                spill.Position = 0;
                return new R2StreamPayload(spill, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<R2StreamResult?> SearchI18nStreamAsync(
        string version,
        string searchTables,
        string criteria,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(criteria))
        {
            var empty = new MemoryStream("[]"u8.ToArray(), writable: false);
            return new R2StreamResult(empty, "application/json", null, FromCache: false, ContentLength: empty.Length);
        }

        Regex regex;
        try
        {
            regex = new Regex(criteria, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, RegexTimeout);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException("Invalid regular expression pattern.");
        }

        var normalizedTables = string.Equals(searchTables, "all", StringComparison.Ordinal)
            ? "all"
            : string.Join(',', searchTables
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(static t => t, StringComparer.Ordinal));

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{normalizedTables}\0{criteria}"));
        var searchHash = Convert.ToHexStringLower(hashBytes);
        var objectKey = r2.BuildVersionedKey(version, "i18n", $"search/{searchHash}.json");

        return await r2.GetOrCreateStreamAsync(
            objectKey,
            "application/json",
            async ct =>
            {
                // 1. Sequentially stream each locale table (constant memory, no multi-locale RAM spike)
                var locales = await GetI18nLocalesAsync(ct).ConfigureAwait(false) ?? [];
                var matchedIds = new HashSet<long>();

                foreach (var locale in locales)
                {
                    ct.ThrowIfCancellationRequested();
                    var localeStream = await GetFullTableStreamAsync(version, $"{I18nTableNamePrefix}{locale}", ct)
                        .ConfigureAwait(false);
                    if (localeStream is null) continue;

                    await using (localeStream.Content.ConfigureAwait(false))
                    {
                        await StreamingJsonProcessor.ScanMatchingI18nIdsAsync(localeStream.Content, regex, matchedIds, ct)
                            .ConfigureAwait(false);
                    }
                }

                var results = new List<CloudflareI18nSearchResult>();
                if (matchedIds.Count > 0)
                {
                    string[] targetTables = normalizedTables == "all"
                        ? (await GetDataTableNamesAsync(ct).ConfigureAwait(false) ?? [])
                        : normalizedTables.Split(',', StringSplitOptions.RemoveEmptyEntries);

                    foreach (var tableName in targetTables)
                    {
                        ct.ThrowIfCancellationRequested();
                        var tableStream = await GetFullTableStreamAsync(version, tableName, ct).ConfigureAwait(false);
                        if (tableStream is null) continue;

                        await using (tableStream.Content.ConfigureAwait(false))
                        {
                            await StreamingJsonProcessor.SearchI18nIdsInTableAsync(
                                tableStream.Content, tableName, matchedIds, results, ct).ConfigureAwait(false);
                        }
                    }
                }

                var spill = r2.CreateSpillStream("tianshi-search-");
                await JsonSerializer.SerializeAsync(spill, results, CamelCaseJsonOptions, ct).ConfigureAwait(false);
                spill.Position = 0;
                return new R2StreamPayload(spill, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Disk-backed low-memory full table preloader with multi-container distributed locking and full verification:
    /// 1. Short-circuits immediately if version completion flag (<c>v/{version}/table/_ready.json</c>) exists.
    /// 2. Acquires an R2 conditional-write distributed lock (<c>v/{version}/table/_preload.lock</c>) with lease heartbeat.
    /// 3. Downloads each Table VFS <c>.chk</c> file to container <c>/tmp</c>, unpacks all missing tables via
    ///    <see cref="RandomAccess"/> into <see cref="SpillToDiskStream"/>, and uploads to R2.
    /// 4. Performs full R2 existence verification across ALL tables in <c>Data/TableCfg/</c>; fails without
    ///    writing <c>_ready.json</c> if any table is missing so retries can resume cleanly.
    /// 5. Builds I18n shards, AudioDialog shards, and D1 NDJSON search index, then writes <c>_ready.json</c>.
    /// </summary>
    public async Task PreloadAllTablesToR2Async(string version, CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
        {
            logger.LogInformation("R2 table preload skipped because R2 is disabled.");
            return;
        }

        if (await IsTablesReadyAsync(version, cancellationToken).ConfigureAwait(false))
        {
            logger.LogInformation("Tables for version {version} already verified (_ready.json present); skipping unpack.", version);
            return;
        }

        await _preloadLocalLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await IsTablesReadyAsync(version, cancellationToken).ConfigureAwait(false))
            {
                logger.LogInformation("Tables for version {version} already verified (_ready.json present); skipping unpack.", version);
                return;
            }

            var readyKey = GetTableReadyKey(version);
            var lockKey = r2.BuildVersionedKey(version, "table", TablePreloadLockFileName);

            await using var distLock = await R2DistributedLock.AcquireOrWaitAsync(
                r2,
                lockKey,
                ct => r2.ExistsAsync(readyKey, ct),
                logger,
                leaseDuration: TimeSpan.FromSeconds(120),
                renewInterval: TimeSpan.FromSeconds(30),
                maxWait: TimeSpan.FromMinutes(10),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            if (distLock is null)
            {
                // Another container finished while we waited
                _preloadedVersion = version;
                logger.LogInformation("Tables for version {version} became ready while waiting for distributed lock.", version);
                return;
            }

            if (await r2.ExistsAsync(readyKey, cancellationToken).ConfigureAwait(false))
            {
                _preloadedVersion = version;
                return;
            }

            await PreloadAndVerifyAllTablesCoreAsync(version, distLock, readyKey, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _preloadLocalLock.Release();
        }
    }

    private async Task PreloadAndVerifyAllTablesCoreAsync(
        string version,
        R2DistributedLock distLock,
        string readyKey,
        CancellationToken cancellationToken)
    {
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null)
        {
            throw new InvalidOperationException($"Table VFS block not available for version {version}.");
        }

        var allTableNames = await GetAllTableNamesAsync(cancellationToken).ConfigureAwait(false) ?? [];
        var locales = await GetI18nLocalesAsync(cancellationToken).ConfigureAwait(false) ?? [];

        // Publish static metadata lists for zero-container Edge Worker serving
        var tablesMetaEtag = await r2.PutBytesAsync(
            r2.BuildVersionedKey(version, "meta", "tables.json"),
            JsonSerializer.SerializeToUtf8Bytes(allTableNames),
            "application/json",
            cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(tablesMetaEtag))
            throw new InvalidOperationException($"Failed to persist meta/tables.json for version {version}.");

        var localesMetaEtag = await r2.PutBytesAsync(
            r2.BuildVersionedKey(version, "meta", "i18n-locales.json"),
            JsonSerializer.SerializeToUtf8Bytes(locales),
            "application/json",
            cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(localesMetaEtag))
            throw new InvalidOperationException($"Failed to persist meta/i18n-locales.json for version {version}.");

        var allEntries = new List<(string TableName, FVFBlockFileInfo FileInfo)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in tableBlock.Files)
        {
            if (!path.StartsWith(TableCfgPrefix, StringComparison.Ordinal)) continue;
            var name = Path.GetFileNameWithoutExtension(path);
            if (!seen.Add(name)) continue;
            if (tableBlock.TryGetFile(path, out var info))
                allEntries.Add((name, info));
        }

        var tablePrefix = r2.BuildVersionedKey(version, "table", string.Empty);
        var existingKeys = await r2.ListPrefixKeysAsync(tablePrefix, cancellationToken).ConfigureAwait(false);

        var pending = allEntries.Where(e => !existingKeys.Contains($"{e.TableName}.json")).ToArray();
        var chunkGroups = pending.GroupBy(static e => e.FileInfo.FileSystemFileName, StringComparer.Ordinal).ToArray();
        var concurrency = Math.Clamp(r2.Options.PreloadTablesConcurrency, 1, 6);

        logger.LogInformation(
            "Disk-backed R2 table preload for {version}: {pending}/{total} pending across {chunks} chunk(s) (concurrency={c}).",
            version, pending.Length, allEntries.Count, chunkGroups.Length, concurrency);

        var failedTables = new System.Collections.Concurrent.ConcurrentBag<string>();

        foreach (var group in chunkGroups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (distLock.IsLeaseLost)
                throw new InvalidOperationException($"Lost R2 distributed lock while unpacking tables for version {version}.");

            var chunkFileName = group.Key;
            string? tempChkPath = null;

            try
            {
                if (tableBlock.FileSource is CloudflareCdnVfsFileSource cfSource)
                {
                    tempChkPath = await cfSource.DownloadToTempFileAsync(tableBlock.BlockHash, chunkFileName, cancellationToken)
                        .ConfigureAwait(false);
                }
                else
                {
                    tempChkPath = Path.Combine(Path.GetTempPath(), $"tianshi-chk-{Guid.NewGuid():N}.chk");
                    await using var src = tableBlock.OpenFileSystemReadStream(chunkFileName);
                    await using var dst = new FileStream(tempChkPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous);
                    await src.CopyToAsync(dst, 64 * 1024, cancellationToken).ConfigureAwait(false);
                }

                using SafeFileHandle handle = File.OpenHandle(tempChkPath, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous | FileOptions.RandomAccess);

                await Parallel.ForEachAsync(
                    group,
                    new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken },
                    async (entry, ct) =>
                    {
                        try
                        {
                            var uploaded = await UnpackSingleTableFromDiskChunkAsync(
                                version, tableBlock, handle, entry.TableName, entry.FileInfo, ct).ConfigureAwait(false);
                            if (!uploaded)
                                failedTables.Add(entry.TableName);
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            failedTables.Add(entry.TableName);
                            logger.LogWarning(ex, "Failed to unpack table '{table}' from chunk '{chunk}'.",
                                entry.TableName, chunkFileName);
                        }
                    }).ConfigureAwait(false);
            }
            finally
            {
                if (tempChkPath is not null)
                {
                    try { File.Delete(tempChkPath); } catch { /* ignore */ }
                }
            }
        }

        if (!failedTables.IsEmpty)
        {
            var sample = string.Join(", ", failedTables.Take(10));
            throw new InvalidOperationException(
                $"Table unpack had {failedTables.Count} failure(s) for version {version} (sample: {sample}); aborting before verification.");
        }

        // Full verification: re-list R2 table prefix and assert 100% of Data/TableCfg tables exist
        var verifiedKeys = await r2.ListPrefixKeysAsync(tablePrefix, cancellationToken).ConfigureAwait(false);
        var missingTables = allEntries
            .Where(e => !verifiedKeys.Contains($"{e.TableName}.json"))
            .Select(static e => e.TableName)
            .ToArray();

        if (missingTables.Length > 0)
        {
            var sample = string.Join(", ", missingTables.Take(10));
            throw new InvalidOperationException(
                $"Full R2 table verification failed for version {version}: {missingTables.Length}/{allEntries.Count} tables missing (sample: {sample}).");
        }

        logger.LogInformation(
            "Full R2 table verification passed for version {version}: {count}/{total} tables persisted.",
            version, allEntries.Count, allEntries.Count);

        // Build R2 i18n shards for each locale (streaming, one locale at a time to keep RAM flat)
        foreach (var locale in locales)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var i18nStream = await GetFullTableStreamAsync(version, $"{I18nTableNamePrefix}{locale}", cancellationToken)
                .ConfigureAwait(false);
            if (i18nStream is null) continue;

            await using (i18nStream.Content.ConfigureAwait(false))
            {
                await shardedIndex.BuildAndUploadI18nShardsAsync(version, locale, i18nStream.Content, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        // Build AudioDialog shards for zero-RAM voice lookup
        var audioDialog = await GetFullTableStreamAsync(version, "AudioDialog", cancellationToken).ConfigureAwait(false);
        if (audioDialog is not null)
        {
            await using (audioDialog.Content.ConfigureAwait(false))
            {
                await shardedIndex.BuildAndUploadAudioDialogShardsAsync(version, audioDialog.Content, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        // Export chunked NDJSON search index to R2 for Cloudflare Workflow -> D1 FTS5 ingestion
        var dataTableNames = await GetDataTableNamesAsync(cancellationToken).ConfigureAwait(false) ?? [];
        await searchIndexExporter.ExportSearchIndexAsync(
            version,
            locales,
            dataTableNames,
            (tbl, ct) => GetFullTableStreamAsync(version, tbl, ct),
            cancellationToken).ConfigureAwait(false);

        if (distLock.IsLeaseLost)
            throw new InvalidOperationException($"Lost R2 distributed lock before writing completion flag for version {version}.");

        // Write version completion flag ONLY after full verification + shards + search index succeed
        var readyPayload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version,
            tableCount = allEntries.Count,
            localeCount = locales.Length,
            verified = true,
            completedAtUtc = DateTimeOffset.UtcNow,
        });

        var readyEtag = await r2.PutBytesAsync(readyKey, readyPayload, "application/json", cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrEmpty(readyEtag))
            throw new InvalidOperationException($"Failed to write table completion flag '{readyKey}' for version {version}.");

        _preloadedVersion = version;
        logger.LogInformation("Wrote table completion flag '{readyKey}' for version {version} ({count} tables).",
            readyKey, version, allEntries.Count);
    }

    private async Task<bool> UnpackSingleTableFromDiskChunkAsync(
        string version,
        VfsBlock tableBlock,
        SafeFileHandle chunkHandle,
        string tableName,
        FVFBlockFileInfo fileInfo,
        CancellationToken cancellationToken)
    {
        var length = checked((int)fileInfo.len);
        var rawBytes = new byte[length];
        var totalRead = 0;
        while (totalRead < length)
        {
            var n = await RandomAccess.ReadAsync(chunkHandle, rawBytes.AsMemory(totalRead), fileInfo.offset + totalRead, cancellationToken)
                .ConfigureAwait(false);
            if (n == 0) break;
            totalRead += n;
        }

        if (fileInfo.bUseEncrypt)
        {
            Span<byte> nonce = stackalloc byte[VFSDefine.BLOCK_HEAD_LEN];
            VfsReader.WriteNonce(nonce, tableBlock.Info.version, fileInfo.ivSeed);
            using var chaCha20 = new CSChaCha20(VFSDefine.DefaultChaChaKey.AsSpan(), nonce, 1);
            chaCha20.DecryptBytes(rawBytes, rawBytes, totalRead);
        }

        await using var rawStream = new MemoryStream(rawBytes, 0, totalRead, writable: false);
        await using var spill = r2.CreateSpillStream("tianshi-preload-");
        await rawStream.DecryptSparkBufferToStreamAsync(spill, cancellationToken).ConfigureAwait(false);
        spill.Position = 0;

        var objectKey = r2.BuildVersionedKey(version, "table", $"{tableName}.json");
        var etag = await r2.PutStreamAsync(objectKey, spill, "application/json", cancellationToken).ConfigureAwait(false);
        return !string.IsNullOrEmpty(etag);
    }

    private async Task<Dictionary<long, string>> ResolveI18nIdsAsync(
        string version,
        string locale,
        HashSet<long> refIds,
        CancellationToken cancellationToken)
    {
        if (refIds.Count == 0)
            return [];

        // Fast path: read only the touched R2 i18n shards
        var fromShards = await shardedIndex.FetchI18nValuesByIdsAsync(version, locale, refIds, cancellationToken)
            .ConfigureAwait(false);
        if (fromShards.Count > 0)
            return fromShards;

        // Fallback if shards haven't been built yet: single streaming scan over full i18n table
        var full = await GetFullTableStreamAsync(version, $"{I18nTableNamePrefix}{locale}", cancellationToken)
            .ConfigureAwait(false);
        if (full is null)
            return [];

        var result = new Dictionary<long, string>(refIds.Count);
        await using (full.Content.ConfigureAwait(false))
        {
            await foreach (var (key, value) in StreamingJsonProcessor.EnumerateTopLevelStringPairsAsync(full.Content, cancellationToken))
            {
                if (long.TryParse(key, out var id) && refIds.Contains(id) && value is not null)
                    result[id] = value;
            }
        }

        return result;
    }
}
