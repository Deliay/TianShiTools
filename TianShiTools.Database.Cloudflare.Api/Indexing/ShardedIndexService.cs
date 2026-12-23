using System.Text;
using System.Text.Json;
using BydTools.VFS;
using BydTools.VFS.Pck;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Storage;

namespace TianShiTools.Database.Cloudflare.Api.Indexing;

/// <summary>
/// Builds and queries sharded, version-scoped R2 indexes so neither the Cloudflare Worker
/// nor the 1 GiB .NET Container needs to hold giant manifests, audio hash maps, or full i18n tables in RAM.
/// </summary>
public sealed class ShardedIndexService(
    R2StorageService r2,
    ILogger<ShardedIndexService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Streams an <c>I18nTextTable_{locale}.json</c> file and splits it into N small R2 shards
    /// (<c>v/{version}/i18n/shards/{locale}/{00..ff}.json</c>) for O(1) edge lookup without loading the full table.
    /// </summary>
    public async Task BuildAndUploadI18nShardsAsync(
        string version,
        string locale,
        Stream i18nJsonStream,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return;

        var shardCount = Math.Clamp(r2.Options.I18nShardCount, 16, 256);
        var buckets = new Dictionary<string, string?>[shardCount];
        for (var i = 0; i < shardCount; i++)
            buckets[i] = new Dictionary<string, string?>(StringComparer.Ordinal);

        await foreach (var (key, value) in EnumerateStringDictionaryStreamingAsync(i18nJsonStream, cancellationToken))
        {
            var idx = (int)(ShardHash.Fnv1a32(key) % (uint)shardCount);
            buckets[idx][key] = value;
        }

        const int concurrency = 16;
        await Parallel.ForEachAsync(
            Enumerable.Range(0, shardCount),
            new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken },
            async (i, ct) =>
            {
                var shardId = i.ToString("x2");
                var objectKey = r2.BuildVersionedKey(version, $"i18n/shards/{locale}", $"{shardId}.json");
                var bytes = JsonSerializer.SerializeToUtf8Bytes(buckets[i]);
                await r2.PutBytesAsync(objectKey, bytes, "application/json", ct).ConfigureAwait(false);
                buckets[i].Clear();
            }).ConfigureAwait(false);

        logger.LogInformation("Uploaded {count} i18n shards for locale '{locale}' (version {version}).",
            shardCount, locale, version);
    }

    public async Task<string?> TryGetI18nKeyFromShardAsync(
        string version,
        string locale,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return null;

        var shardId = ShardHash.ComputeShardId(key, r2.Options.I18nShardCount);
        var objectKey = r2.BuildVersionedKey(version, $"i18n/shards/{locale}", $"{shardId}.json");
        var bytes = await r2.TryGetBytesAsync(objectKey, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
            return null;

        using var doc = JsonDocument.Parse(bytes);
        if (doc.RootElement.ValueKind == JsonValueKind.Object
            && doc.RootElement.TryGetProperty(key, out var val))
        {
            return val.ValueKind == JsonValueKind.String ? val.GetString() : val.ToString();
        }

        return null;
    }

    public async Task<Dictionary<long, string>> FetchI18nValuesByIdsAsync(
        string version,
        string locale,
        IReadOnlyCollection<long> ids,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<long, string>(ids.Count);
        if (!r2.IsEnabled || ids.Count == 0)
            return result;

        var shardCount = Math.Clamp(r2.Options.I18nShardCount, 16, 256);
        var byShard = new Dictionary<string, List<(long Id, string Key)>>(StringComparer.Ordinal);

        foreach (var id in ids)
        {
            if (id == 0) continue;
            var key = id.ToString();
            var shardId = ShardHash.ComputeShardId(key, shardCount);
            if (!byShard.TryGetValue(shardId, out var list))
            {
                list = [];
                byShard[shardId] = list;
            }
            list.Add((id, key));
        }

        const int concurrency = 16;
        var gate = new Lock();

        await Parallel.ForEachAsync(
            byShard,
            new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken },
            async (kv, ct) =>
            {
                var objectKey = r2.BuildVersionedKey(version, $"i18n/shards/{locale}", $"{kv.Key}.json");
                var bytes = await r2.TryGetBytesAsync(objectKey, ct).ConfigureAwait(false);
                if (bytes is null)
                    return;

                using var doc = JsonDocument.Parse(bytes);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return;

                lock (gate)
                {
                    foreach (var (id, key) in kv.Value)
                    {
                        if (doc.RootElement.TryGetProperty(key, out var val))
                        {
                            result[id] = val.ValueKind == JsonValueKind.String ? val.GetString()! : val.ToString();
                        }
                    }
                }
            }).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// Materializes Bundle folder trees, file lists, and sharded asset lookup tables into R2
    /// so the Edge Worker can serve directory listings directly and the Container can locate
    /// any single asset with 1 tiny shard GET instead of loading <c>manifest.hgmmap</c>.
    /// </summary>
    public async Task BuildAndUploadBundleIndexesAsync(
        string version,
        VfsManifest manifest,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return;

        var shardCount = Math.Clamp(r2.Options.BundleShardCount, 16, 256);
        var assetShards = new Dictionary<string, BundleAssetShardEntry>[shardCount];
        for (var i = 0; i < shardCount; i++)
            assetShards[i] = new Dictionary<string, BundleAssetShardEntry>(StringComparer.Ordinal);

        var foldersToVisit = new Queue<string>();
        var visitedFolders = new HashSet<string>(StringComparer.Ordinal);
        foldersToVisit.Enqueue(string.Empty);
        visitedFolders.Add(string.Empty);

        var treeOutputs = new List<(string Folder, string[] SubFolders, string[] Files)>();

        while (foldersToVisit.Count > 0)
        {
            var folder = foldersToVisit.Dequeue();
            var subFolders = manifest.GetFolders(folder).ToArray();
            var files = string.IsNullOrEmpty(folder) ? [] : manifest.GetFiles(folder).ToArray();
            treeOutputs.Add((folder, subFolders, files));

            foreach (var sub in subFolders)
            {
                var childPath = string.IsNullOrEmpty(folder) ? sub : $"{folder}/{sub}";
                if (visitedFolders.Add(childPath))
                    foldersToVisit.Enqueue(childPath);
            }
        }

        foreach (var path in manifest.Files)
        {
            if (!manifest.TryGetAssetInfo(path, out var assetInfo))
                continue;
            if (!ExtractContext.TryGetValue(assetInfo.Path.AsSpan(), out var extractContext))
                continue;
            if (!manifest.TryGetFileBundleInfo(assetInfo, out var bundleFile))
                continue;

            var idx = (int)(ShardHash.Fnv1a32(assetInfo.Path) % (uint)shardCount);
            assetShards[idx][assetInfo.Path] = new BundleAssetShardEntry(
                assetInfo.Path,
                bundleFile.Name,
                extractContext.Ext);
        }

        const int concurrency = 16;

        await Parallel.ForEachAsync(
            treeOutputs,
            new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken },
            async (entry, ct) =>
            {
                var folderKey = ShardHash.ComputeFolderKey(entry.Folder);
                var treeBytes = JsonSerializer.SerializeToUtf8Bytes(entry.SubFolders);
                await r2.PutBytesAsync(
                    r2.BuildVersionedKey(version, "vfs/bundle/tree", $"{folderKey}.json"),
                    treeBytes,
                    "application/json",
                    ct).ConfigureAwait(false);

                if (!string.IsNullOrEmpty(entry.Folder))
                {
                    var filesBytes = JsonSerializer.SerializeToUtf8Bytes(entry.Files);
                    await r2.PutBytesAsync(
                        r2.BuildVersionedKey(version, "vfs/bundle/files", $"{folderKey}.json"),
                        filesBytes,
                        "application/json",
                        ct).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);

        await Parallel.ForEachAsync(
            Enumerable.Range(0, shardCount),
            new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken },
            async (i, ct) =>
            {
                var shardId = i.ToString("x2");
                var bytes = JsonSerializer.SerializeToUtf8Bytes(assetShards[i], JsonOptions);
                await r2.PutBytesAsync(
                    r2.BuildVersionedKey(version, "vfs/bundle/asset-shards", $"{shardId}.json"),
                    bytes,
                    "application/json",
                    ct).ConfigureAwait(false);
                assetShards[i].Clear();
            }).ConfigureAwait(false);

        logger.LogInformation(
            "Uploaded {folders} bundle directory nodes and {shards} asset shards for version {version}.",
            treeOutputs.Count, shardCount, version);
    }

    public async Task<BundleAssetShardEntry?> TryGetBundleAssetFromShardAsync(
        string version,
        string assetPath,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return null;

        var shardId = ShardHash.ComputeShardId(assetPath, r2.Options.BundleShardCount);
        var key = r2.BuildVersionedKey(version, "vfs/bundle/asset-shards", $"{shardId}.json");
        var bytes = await r2.TryGetBytesAsync(key, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
            return null;

        var dict = JsonSerializer.Deserialize<Dictionary<string, BundleAssetShardEntry>>(bytes, JsonOptions);
        return dict is not null && dict.TryGetValue(assetPath, out var entry) ? entry : null;
    }

    /// <summary>
    /// Materializes sharded audio hash lookup tables (<c>v/{version}/audio/hash-shards/{00..ff}.json</c>)
    /// and language list (<c>v/{version}/audio/languages.json</c>) to R2.
    /// </summary>
    public async Task BuildAndUploadAudioShardsAsync(
        string version,
        IReadOnlyList<(EVFSBlockType Block, string Path, PckContent Content, string[] Languages)> pcks,
        string[] supportedLanguages,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return;

        await r2.PutBytesAsync(
            r2.BuildVersionedKey(version, "audio", "languages.json"),
            JsonSerializer.SerializeToUtf8Bytes(supportedLanguages),
            "application/json",
            cancellationToken).ConfigureAwait(false);

        var shardCount = Math.Clamp(r2.Options.AudioShardCount, 16, 256);
        var shards = new Dictionary<ulong, List<AudioHashShardEntry>>[shardCount];
        for (var i = 0; i < shardCount; i++)
            shards[i] = new Dictionary<ulong, List<AudioHashShardEntry>>();

        foreach (var (block, path, content, langs) in pcks)
        {
            foreach (var entry in content.Entries)
            {
                var idx = (int)(entry.FileId % (ulong)shardCount);
                if (!shards[idx].TryGetValue(entry.FileId, out var list))
                {
                    list = [];
                    shards[idx][entry.FileId] = list;
                }

                list.Add(new AudioHashShardEntry(
                    block,
                    path,
                    entry.Offset,
                    entry.Size,
                    entry.LanguageId,
                    entry.SectorType,
                    content.Encrypted,
                    langs));
            }
        }

        const int concurrency = 16;
        await Parallel.ForEachAsync(
            Enumerable.Range(0, shardCount),
            new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken },
            async (i, ct) =>
            {
                var shardId = i.ToString("x2");
                var bytes = JsonSerializer.SerializeToUtf8Bytes(shards[i], JsonOptions);
                await r2.PutBytesAsync(
                    r2.BuildVersionedKey(version, "audio/hash-shards", $"{shardId}.json"),
                    bytes,
                    "application/json",
                    ct).ConfigureAwait(false);
                shards[i].Clear();
            }).ConfigureAwait(false);

        logger.LogInformation("Uploaded {shards} audio hash shards for version {version}.", shardCount, version);
    }

    public async Task<List<AudioHashShardEntry>?> TryGetAudioEntriesFromShardAsync(
        string version,
        ulong hash,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return null;

        var shardId = ShardHash.ComputeShardId(hash, r2.Options.AudioShardCount);
        var key = r2.BuildVersionedKey(version, "audio/hash-shards", $"{shardId}.json");
        var bytes = await r2.TryGetBytesAsync(key, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
            return null;

        var dict = JsonSerializer.Deserialize<Dictionary<ulong, List<AudioHashShardEntry>>>(bytes, JsonOptions);
        return dict is not null && dict.TryGetValue(hash, out var list) ? list : null;
    }

    /// <summary>
    /// Splits <c>AudioDialog.json</c> into 64 small shards (<c>v/{version}/audio/dialog-shards/{00..3f}.json</c>)
    /// mapping <c>voIdHash -> path</c>, avoiding keeping the full AudioDialog table in RAM.
    /// </summary>
    public async Task BuildAndUploadAudioDialogShardsAsync(
        string version,
        Stream audioDialogJsonStream,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return;

        var shardCount = Math.Clamp(r2.Options.DialogShardCount, 16, 256);
        var shards = new Dictionary<string, string>[shardCount];
        for (var i = 0; i < shardCount; i++)
            shards[i] = new Dictionary<string, string>(StringComparer.Ordinal);

        var allPaths = new HashSet<string>(StringComparer.Ordinal);

        using var doc = await JsonDocument.ParseAsync(audioDialogJsonStream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.Object
                    && prop.Value.TryGetProperty("path"u8, out var pathProp)
                    && pathProp.GetString() is { Length: > 0 } path)
                {
                    allPaths.Add(path);
                    var idx = (int)(ShardHash.Fnv1a32(prop.Name) % (uint)shardCount);
                    shards[idx][prop.Name] = path;
                }
            }
        }

        await r2.PutBytesAsync(
            r2.BuildVersionedKey(version, "audio", "dialogs/files.json"),
            JsonSerializer.SerializeToUtf8Bytes(allPaths),
            "application/json",
            cancellationToken).ConfigureAwait(false);

        const int concurrency = 16;
        await Parallel.ForEachAsync(
            Enumerable.Range(0, shardCount),
            new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken },
            async (i, ct) =>
            {
                var shardId = i.ToString("x2");
                var bytes = JsonSerializer.SerializeToUtf8Bytes(shards[i]);
                await r2.PutBytesAsync(
                    r2.BuildVersionedKey(version, "audio/dialog-shards", $"{shardId}.json"),
                    bytes,
                    "application/json",
                    ct).ConfigureAwait(false);
                shards[i].Clear();
            }).ConfigureAwait(false);

        logger.LogInformation("Uploaded {shards} audio dialog shards and {paths} dialog paths for version {version}.",
            shardCount, allPaths.Count, version);
    }

    public async Task<string?> TryGetDialogPathFromShardAsync(
        string version,
        string voId,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return null;

        var hashKey = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();
        var shardId = ShardHash.ComputeShardId(hashKey, r2.Options.DialogShardCount);
        var key = r2.BuildVersionedKey(version, "audio/dialog-shards", $"{shardId}.json");
        var bytes = await r2.TryGetBytesAsync(key, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
            return null;

        using var doc = JsonDocument.Parse(bytes);
        if (doc.RootElement.ValueKind == JsonValueKind.Object
            && doc.RootElement.TryGetProperty(hashKey, out var val)
            && val.ValueKind == JsonValueKind.String)
        {
            return val.GetString();
        }

        return null;
    }

    private static IAsyncEnumerable<(string Key, string? Value)> EnumerateStringDictionaryStreamingAsync(
        Stream jsonStream,
        CancellationToken cancellationToken)
    {
        if (jsonStream.CanSeek)
            jsonStream.Position = 0;
        return Streaming.StreamingJsonProcessor.EnumerateTopLevelStringPairsAsync(jsonStream, cancellationToken);
    }
}
