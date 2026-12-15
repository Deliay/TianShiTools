using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BydTools.VFS;
using Microsoft.Extensions.Caching.Memory;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Direct.Api.Cache;

namespace TianShiTools.Database.Direct.Api.Endfield;

public sealed record DirectI18nAnalysisResult(string Table, string Path, long Id);

/// <summary>
/// Direct API service for DataTable and I18n operations backed by version-scoped S3 caching,
/// in-memory caching for i18n keys, and optional full-table S3 preloading on version updates.
/// </summary>
public sealed class DirectTableService(
    VfsDirectory vfs,
    S3CacheService s3Cache,
    IMemoryCache memoryCache,
    ILogger<DirectTableService> logger)
{
    private const string TableCfgPrefix = "Data/TableCfg/";
    private const string I18nTablePrefix = "Data/TableCfg/I18nTextTable_";
    private const string I18nTableNamePrefix = "I18nTextTable_";

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan I18nFullTableMemoryTtl = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, string?> _i18nKeyCache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _localeLoadLocks = new(StringComparer.Ordinal);
    private volatile int _generation;

    private readonly record struct PathSegment(string? PropertyName, int ArrayIndex);

    private readonly record struct CharacterBrief(
        JsonElement charId,
        JsonElement name,
        JsonElement rarity,
        JsonElement charTypeId,
        JsonElement profession,
        JsonElement weaponType,
        JsonElement sortOrder,
        JsonElement mainAttrType,
        JsonElement subAttrType);

    private readonly record struct WeaponBrief(
        JsonElement weaponId,
        JsonElement rarity,
        JsonElement weaponType);

    private readonly record struct ItemBrief(
        JsonElement id,
        JsonElement iconId,
        JsonElement name,
        JsonElement rarity,
        JsonElement showingType,
        JsonElement type,
        JsonElement sortId1,
        JsonElement sortId2);

    public void Reset()
    {
        Interlocked.Increment(ref _generation);
        _i18nKeyCache.Clear();
    }

    public async ValueTask<string[]?> GetAllTableNamesAsync(CancellationToken cancellationToken = default)
    {
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null) return null;

        return tableBlock.Files
            .Select(static f => Path.GetFileNameWithoutExtension(f))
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
    /// Gets the full UTF-8 JSON bytes of a table via S3 cache strategy
    /// (cache hit from S3; on miss, unpacks from CDN VFS and uploads to S3).
    /// </summary>
    public async Task<byte[]?> GetFullTableBytesAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return null;

        return await s3Cache.GetOrCreateBytesAsync(
            version,
            category: "table",
            key: $"{tableName}.json",
            contentType: "application/json",
            factory: async ct => await UnpackTableFromVfsAsync(tableName, ct).ConfigureAwait(false),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the full table as a stream via S3 cache strategy.
    /// </summary>
    public async Task<S3CacheResult?> GetFullTableStreamAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return null;

        return await s3Cache.GetOrCreateAsync(
            version,
            category: "table",
            key: $"{tableName}.json",
            defaultContentType: "application/json",
            factory: async ct =>
            {
                var bytes = await UnpackTableFromVfsAsync(tableName, ct).ConfigureAwait(false);
                return bytes is null ? null : new S3CachePayload(bytes, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets all keys of a table, cached in S3 (<c>table/{table}_keys.json</c>).
    /// </summary>
    public async Task<S3CacheResult?> GetTableKeysStreamAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return null;

        return await s3Cache.GetOrCreateAsync(
            version,
            category: "table",
            key: $"{tableName}_keys.json",
            defaultContentType: "application/json",
            factory: async ct =>
            {
                var fullBytes = await GetFullTableBytesAsync(version, tableName, ct).ConfigureAwait(false);
                if (fullBytes is null) return null;

                using var doc = JsonDocument.Parse(fullBytes);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

                var keys = new List<string>();
                foreach (var prop in doc.RootElement.EnumerateObject())
                    keys.Add(prop.Name);

                var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(keys, CamelCaseJsonOptions);
                return new S3CachePayload(payloadBytes, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets brief summary items for supported tables (<c>CharacterTable</c>, <c>WeaponBasicTable</c>, <c>ItemTable</c>),
    /// cached in S3 (<c>table/{table}_brief.json</c>). Returns <c>null</c> if unsupported or missing.
    /// </summary>
    public async Task<S3CacheResult?> GetTableBriefStreamAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (tableName is not ("CharacterTable" or "WeaponBasicTable" or "ItemTable"))
            return null;

        return await s3Cache.GetOrCreateAsync(
            version,
            category: "table",
            key: $"{tableName}_brief.json",
            defaultContentType: "application/json",
            factory: async ct =>
            {
                var fullBytes = await GetFullTableBytesAsync(version, tableName, ct).ConfigureAwait(false);
                if (fullBytes is null) return null;

                using var doc = JsonDocument.Parse(fullBytes);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

                byte[] payloadBytes = tableName switch
                {
                    "CharacterTable" => SerializeBriefList(doc.RootElement, ExtractCharacterBrief),
                    "WeaponBasicTable" => SerializeBriefList(doc.RootElement, ExtractWeaponBrief),
                    "ItemTable" => SerializeBriefList(doc.RootElement, ExtractItemBrief),
                    _ => [],
                };

                return payloadBytes.Length == 0 ? null : new S3CachePayload(payloadBytes, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets a single entry by key from a table:
    /// checks S3 for the specific key; on miss, fetches the full table via S3 cache strategy
    /// (downloading to S3 if absent), extracts the key, caches that key's full JSON to S3, and returns it.
    /// </summary>
    public async Task<S3CacheResult?> GetTableKeyStreamAsync(
        string version,
        string tableName,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(key))
            return null;

        return await s3Cache.GetOrCreateAsync(
            version,
            category: "table",
            key: $"item/{tableName}/{key}.json",
            defaultContentType: "application/json",
            factory: async ct =>
            {
                var fullBytes = await GetFullTableBytesAsync(version, tableName, ct).ConfigureAwait(false);
                if (fullBytes is null) return null;

                using var doc = JsonDocument.Parse(fullBytes);
                if (doc.RootElement.ValueKind != JsonValueKind.Object
                    || !doc.RootElement.TryGetProperty(key, out var entry))
                {
                    return null;
                }

                var entryBytes = JsonSerializer.SerializeToUtf8Bytes(entry);
                return new S3CachePayload(entryBytes, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets a single i18n value by locale and key:
    /// checks in-memory cache for the specific key; on miss, reads the full i18n table via S3 cache strategy,
    /// caches the specific key's full content in memory, and returns it.
    /// </summary>
    public async ValueTask<string?> GetI18nKeyAsync(
        string version,
        string locale,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(locale) || string.IsNullOrWhiteSpace(key))
            return null;

        var cacheKey = $"{version}\0{locale}\0{key}";
        if (_i18nKeyCache.TryGetValue(cacheKey, out var cachedValue))
            return cachedValue;

        var localeDict = await GetLocaleDictionaryAsync(version, locale, cancellationToken).ConfigureAwait(false);
        if (localeDict is null)
            return null;

        localeDict.TryGetValue(key, out var value);
        _i18nKeyCache[cacheKey] = value;
        return value;
    }

    /// <summary>
    /// Gets the translation dictionary (<c>Dictionary&lt;long, string&gt;</c>) for all i18n references in a table,
    /// cached in S3 (<c>i18n/dict/{locale}/{table}.json</c>).
    /// </summary>
    public async Task<S3CacheResult?> GetTableAllTranslateDictStreamAsync(
        string version,
        string locale,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(locale) || string.IsNullOrWhiteSpace(tableName))
            return null;

        return await s3Cache.GetOrCreateAsync(
            version,
            category: "i18n",
            key: $"dict/{locale}/{tableName}.json",
            defaultContentType: "application/json",
            factory: async ct =>
            {
                var localeDict = await GetLocaleDictionaryAsync(version, locale, ct).ConfigureAwait(false);
                if (localeDict is null) return null;

                var fullBytes = await GetFullTableBytesAsync(version, tableName, ct).ConfigureAwait(false);
                if (fullBytes is null) return null;

                using var doc = JsonDocument.Parse(fullBytes);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

                var result = new Dictionary<long, string>();
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    CollectI18NRefs(prop.Value, localeDict, result);
                }

                var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(result);
                return new S3CachePayload(payloadBytes, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the translation dictionary (<c>Dictionary&lt;long, string&gt;</c>) for a single key in a table,
    /// cached in S3 (<c>i18n/dict/{locale}/{table}/{key}.json</c>).
    /// </summary>
    public async Task<S3CacheResult?> GetTableKeyTranslateDictStreamAsync(
        string version,
        string locale,
        string tableName,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(locale) || string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(key))
            return null;

        return await s3Cache.GetOrCreateAsync(
            version,
            category: "i18n",
            key: $"dict/{locale}/{tableName}/{key}.json",
            defaultContentType: "application/json",
            factory: async ct =>
            {
                var localeDict = await GetLocaleDictionaryAsync(version, locale, ct).ConfigureAwait(false);
                if (localeDict is null) return null;

                var entryResult = await GetTableKeyStreamAsync(version, tableName, key, ct).ConfigureAwait(false);
                if (entryResult is null) return null;

                await using (entryResult.Content)
                {
                    using var doc = await JsonDocument.ParseAsync(entryResult.Content, cancellationToken: ct).ConfigureAwait(false);
                    var result = new Dictionary<long, string>();
                    CollectI18NRefs(doc.RootElement, localeDict, result);

                    var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(result);
                    return new S3CachePayload(payloadBytes, "application/json");
                }
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Searches localized text across all languages and target data tables:
    /// loads all language files and target tables via S3 cache strategy, searches in memory,
    /// caches the search result to S3 (<c>i18n/search/{sha256}.json</c>), and returns it.
    /// </summary>
    public async Task<S3CacheResult?> SearchI18nStreamAsync(
        string version,
        string searchTables,
        string criteria,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(criteria))
        {
            var empty = JsonSerializer.SerializeToUtf8Bytes(Array.Empty<DirectI18nAnalysisResult>(), CamelCaseJsonOptions);
            return new S3CacheResult(new MemoryStream(empty, writable: false), "application/json", null, FromCache: false);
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

        return await s3Cache.GetOrCreateAsync(
            version,
            category: "i18n",
            key: $"search/{searchHash}.json",
            defaultContentType: "application/json",
            factory: async ct =>
            {
                // 1. Load all language full files (via S3 cache strategy) and search in memory
                var locales = await GetI18nLocalesAsync(ct).ConfigureAwait(false) ?? [];
                var matchedIds = new HashSet<long>();

                foreach (var locale in locales)
                {
                    ct.ThrowIfCancellationRequested();
                    var localeDict = await GetLocaleDictionaryAsync(version, locale, ct).ConfigureAwait(false);
                    if (localeDict is null) continue;

                    foreach (var (idKey, text) in localeDict)
                    {
                        if (text is not null && regex.IsMatch(text) && long.TryParse(idKey, out var id))
                        {
                            matchedIds.Add(id);
                        }
                    }
                }

                var results = new List<DirectI18nAnalysisResult>();
                if (matchedIds.Count > 0)
                {
                    // 2. Load target tables (via S3 cache strategy) and search in memory
                    string[] targetTables = normalizedTables == "all"
                        ? (await GetDataTableNamesAsync(ct).ConfigureAwait(false) ?? [])
                        : normalizedTables.Split(',', StringSplitOptions.RemoveEmptyEntries);

                    var pathStack = new List<PathSegment>(16);
                    var pathBuilder = new StringBuilder(128);

                    foreach (var tableName in targetTables)
                    {
                        ct.ThrowIfCancellationRequested();
                        var tableBytes = await GetFullTableBytesAsync(version, tableName, ct).ConfigureAwait(false);
                        if (tableBytes is null) continue;

                        using var doc = JsonDocument.Parse(tableBytes);
                        if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;

                        foreach (var prop in doc.RootElement.EnumerateObject())
                        {
                            pathStack.Clear();
                            pathStack.Add(new PathSegment(prop.Name, -1));
                            SearchInElement(prop.Value, tableName, matchedIds, pathStack, pathBuilder, results);
                        }
                    }
                }

                var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(results, CamelCaseJsonOptions);
                return new S3CachePayload(payloadBytes, "application/json");
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Preloads all tables (including I18n tables) for <paramref name="version"/> into S3 by
    /// downloading the Table VFS block's <c>.blc</c> manifest and full <c>.chk</c> chunk files once,
    /// then unpacking all missing tables in memory and uploading them to S3.
    /// </summary>
    public async Task PreloadAllTablesToS3Async(string version, CancellationToken cancellationToken = default)
    {
        if (!s3Cache.IsEnabled)
        {
            logger.LogInformation("Table S3 preload skipped for version {version} because S3 cache is disabled.", version);
            return;
        }

        // Ensures the Table block's .blc manifest is downloaded & decrypted
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null)
        {
            logger.LogWarning("Table S3 preload skipped for version {version}: Table VFS block not available.", version);
            return;
        }

        var allTableEntries = new List<(string TableName, FVFBlockFileInfo FileInfo)>();
        var seenTables = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in tableBlock.Files)
        {
            if (!path.StartsWith(TableCfgPrefix, StringComparison.Ordinal))
                continue;

            var tableName = Path.GetFileNameWithoutExtension(path);
            if (!seenTables.Add(tableName))
                continue;

            if (tableBlock.TryGetFile(path, out var fileInfo))
            {
                allTableEntries.Add((tableName, fileInfo));
            }
        }

        if (allTableEntries.Count == 0)
            return;

        logger.LogInformation("Starting full-chunk S3 table preload for version {version} ({total} tables)...", version, allTableEntries.Count);
        var existingKeys = await s3Cache.ListCategoryKeysAsync(version, "table", cancellationToken).ConfigureAwait(false);

        var toUpload = allTableEntries
            .Where(entry => !existingKeys.Contains($"{entry.TableName}.json"))
            .ToArray();

        var skipped = allTableEntries.Count - toUpload.Length;
        if (toUpload.Length == 0)
        {
            logger.LogInformation("All {total} tables are already cached in S3 for version {version}.", allTableEntries.Count, version);
            return;
        }

        // Group missing tables by their backing .chk file so each chunk is downloaded only once in full
        var chunkGroups = toUpload
            .GroupBy(static entry => entry.FileInfo.FileSystemFileName, StringComparer.Ordinal)
            .ToArray();

        logger.LogInformation(
            "Downloading {chunkCount} full Table VFS chunk(s) to unpack {pending} tables (skipping {skipped} already cached) for version {version}...",
            chunkGroups.Length, toUpload.Length, skipped, version);

        var concurrency = Math.Clamp(s3Cache.Options.PreloadTablesConcurrency, 1, 32);
        var uploaded = 0;
        var failed = 0;

        foreach (var chunkGroup in chunkGroups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunkFileName = chunkGroup.Key;
            byte[] chunkBytes;

            try
            {
                chunkBytes = await ReadFullChunkBytesAsync(tableBlock, chunkFileName, cancellationToken).ConfigureAwait(false);
                logger.LogInformation(
                    "Downloaded Table VFS chunk '{chunk}' ({sizeMB:F2} MB); unpacking {count} tables...",
                    chunkFileName, chunkBytes.Length / (1024d * 1024d), chunkGroup.Count());
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var groupCount = chunkGroup.Count();
                Interlocked.Add(ref failed, groupCount);
                logger.LogError(ex, "Failed to download Table VFS chunk '{chunk}' ({count} tables skipped) for version {version}.",
                    chunkFileName, groupCount, version);
                continue;
            }

            await Parallel.ForEachAsync(
                chunkGroup,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = concurrency,
                    CancellationToken = cancellationToken,
                },
                async (entry, ct) =>
                {
                    try
                    {
                        var didUpload = await s3Cache.EnsureCachedAsync(
                            version,
                            category: "table",
                            key: $"{entry.TableName}.json",
                            contentType: "application/json",
                            factory: async innerCt => await tableBlock.ExtractAsSparkBufferUtf8FromChunkAsync(
                                chunkBytes, in entry.FileInfo, default(JsonWriterOptions), innerCt).ConfigureAwait(false),
                            cancellationToken: ct).ConfigureAwait(false);

                        if (didUpload)
                            Interlocked.Increment(ref uploaded);
                        else
                            Interlocked.Increment(ref skipped);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref failed);
                        logger.LogWarning(ex, "Failed to unpack/upload table '{tableName}' from chunk '{chunk}' for version {version}.",
                            entry.TableName, chunkFileName, version);
                    }
                }).ConfigureAwait(false);
        }

        logger.LogInformation(
            "Completed full-chunk S3 table preload for version {version}: chunks={chunks}, uploaded={uploaded}, skipped={skipped}, failed={failed}, total={total}.",
            version, chunkGroups.Length, uploaded, skipped, failed, allTableEntries.Count);
    }

    private static async Task<byte[]> ReadFullChunkBytesAsync(VfsBlock tableBlock, string chunkFileName, CancellationToken cancellationToken)
    {
        if (tableBlock.FileSource is { } fileSource)
        {
            return await fileSource.ReadAllBytesAsync(tableBlock.BlockHash, chunkFileName, cancellationToken)
                .ConfigureAwait(false);
        }

        await using var stream = tableBlock.OpenFileSystemReadStream(chunkFileName);
        using var ms = stream.CanSeek && stream.Length is > 0 and <= int.MaxValue
            ? new MemoryStream((int)stream.Length)
            : new MemoryStream();
        await stream.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
        return ms.ToArray();
    }

    private async Task<byte[]?> UnpackTableFromVfsAsync(string tableName, CancellationToken cancellationToken)
    {
        var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
        if (tableBlock is null || !tableBlock.TryGetFile($"{TableCfgPrefix}{tableName}.bytes", out var vfsFile))
            return null;

        return await tableBlock.ExtractAsSparkBufferUtf8Async(vfsFile, default(JsonWriterOptions), cancellationToken)
            .ConfigureAwait(false);
    }

    private async ValueTask<FrozenDictionary<string, string?>?> GetLocaleDictionaryAsync(
        string version,
        string locale,
        CancellationToken cancellationToken)
    {
        var memKey = $"direct_i18n_locale:{_generation}:{version}:{locale}";
        if (memoryCache.TryGetValue(memKey, out FrozenDictionary<string, string?>? cached))
            return cached;

        var locLock = _localeLoadLocks.GetOrAdd(memKey, static _ => new SemaphoreSlim(1, 1));
        await locLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (memoryCache.TryGetValue(memKey, out cached))
                return cached;

            var fullBytes = await GetFullTableBytesAsync(version, $"{I18nTableNamePrefix}{locale}", cancellationToken)
                .ConfigureAwait(false);
            if (fullBytes is null)
                return null;

            using var doc = JsonDocument.Parse(fullBytes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            var dict = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                dict[prop.Name] = prop.Value.ValueKind == JsonValueKind.String
                    ? prop.Value.GetString()
                    : prop.Value.ToString();
            }

            var frozen = dict.ToFrozenDictionary(StringComparer.Ordinal);
            memoryCache.Set(memKey, frozen, new MemoryCacheEntryOptions
            {
                SlidingExpiration = I18nFullTableMemoryTtl,
            });
            return frozen;
        }
        finally
        {
            locLock.Release();
        }
    }

    private static bool TryGetI18NRefId(JsonElement jsonElement, out long id)
    {
        id = 0;
        if (jsonElement.ValueKind != JsonValueKind.Object) return false;

        var hasId = false;
        var hasText = false;
        var count = 0;

        foreach (var prop in jsonElement.EnumerateObject())
        {
            count++;
            if (count > 2) return false;
            if (prop.NameEquals("id"u8) && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt64(out id))
                hasId = true;
            else if (prop.NameEquals("text"u8) && prop.Value.ValueKind == JsonValueKind.String)
                hasText = true;
            else
                return false;
        }

        return hasId && hasText && count == 2;
    }

    private static void CollectI18NRefs(
        JsonElement jsonElement,
        FrozenDictionary<string, string?> localeDict,
        Dictionary<long, string> result)
    {
        switch (jsonElement.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var element in jsonElement.EnumerateArray())
                {
                    if (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                        CollectI18NRefs(element, localeDict, result);
                }
                break;

            case JsonValueKind.Object:
                if (TryGetI18NRefId(jsonElement, out var id))
                {
                    if (id != 0 && !result.ContainsKey(id))
                    {
                        localeDict.TryGetValue(id.ToString(), out var text);
                        result[id] = text!;
                    }
                }
                else
                {
                    foreach (var prop in jsonElement.EnumerateObject())
                    {
                        if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                            CollectI18NRefs(prop.Value, localeDict, result);
                    }
                }
                break;
        }
    }

    private static string BuildPath(List<PathSegment> pathStack, StringBuilder sb)
    {
        sb.Clear();
        sb.Append('$');
        for (var i = 0; i < pathStack.Count; i++)
        {
            var seg = pathStack[i];
            if (seg.PropertyName is not null)
                sb.Append('.').Append(seg.PropertyName);
            else
                sb.Append('[').Append(seg.ArrayIndex).Append(']');
        }
        return sb.ToString();
    }

    private static void SearchInElement(
        JsonElement element,
        string tableName,
        HashSet<long> matchedIds,
        List<PathSegment> pathStack,
        StringBuilder pathBuilder,
        List<DirectI18nAnalysisResult> results)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("id"u8, out var idProp)
                    && idProp.ValueKind == JsonValueKind.Number
                    && idProp.TryGetInt64(out var id)
                    && matchedIds.Contains(id))
                {
                    results.Add(new DirectI18nAnalysisResult(tableName, BuildPath(pathStack, pathBuilder), id));
                }

                foreach (var prop in element.EnumerateObject())
                {
                    if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        pathStack.Add(new PathSegment(prop.Name, -1));
                        SearchInElement(prop.Value, tableName, matchedIds, pathStack, pathBuilder, results);
                        pathStack.RemoveAt(pathStack.Count - 1);
                    }
                }
                break;

            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    if (item.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        pathStack.Add(new PathSegment(null, index));
                        SearchInElement(item, tableName, matchedIds, pathStack, pathBuilder, results);
                        pathStack.RemoveAt(pathStack.Count - 1);
                    }
                    index++;
                }
                break;
        }
    }

    private static byte[] SerializeBriefList<TBrief>(JsonElement root, Func<JsonElement, TBrief> extractor)
    {
        var list = new List<TBrief>();
        foreach (var prop in root.EnumerateObject())
        {
            list.Add(extractor(prop.Value));
        }
        return JsonSerializer.SerializeToUtf8Bytes(list);
    }

    private static CharacterBrief ExtractCharacterBrief(JsonElement character) => new(
        character.GetProperty("charId"u8),
        character.GetProperty("name"u8),
        character.GetProperty("rarity"u8),
        character.GetProperty("charTypeId"u8),
        character.GetProperty("profession"u8),
        character.GetProperty("weaponType"u8),
        character.GetProperty("sortOrder"u8),
        character.GetProperty("mainAttrType"u8),
        character.GetProperty("subAttrType"u8));

    private static WeaponBrief ExtractWeaponBrief(JsonElement weapon) => new(
        weapon.GetProperty("weaponId"u8),
        weapon.GetProperty("rarity"u8),
        weapon.GetProperty("weaponType"u8));

    private static ItemBrief ExtractItemBrief(JsonElement item) => new(
        item.GetProperty("id"u8),
        item.GetProperty("iconId"u8),
        item.GetProperty("name"u8),
        item.GetProperty("rarity"u8),
        item.GetProperty("showingType"u8),
        item.GetProperty("type"u8),
        item.GetProperty("sortId1"u8),
        item.GetProperty("sortId2"u8));
}
