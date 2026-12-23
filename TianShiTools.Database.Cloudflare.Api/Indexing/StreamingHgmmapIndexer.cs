using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Text.Json;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Storage;

namespace TianShiTools.Database.Cloudflare.Api.Indexing;

/// <summary>
/// Disk-backed streaming parser for <c>manifest.hgmmap</c> that avoids materializing
/// the full Brotli payload, <see cref="ManifestScheme"/>, Bundle dependency arrays, or <see cref="VfsManifest"/> in RAM.
/// Decompresses directly to container <c>/tmp</c> disk, extracts only <c>Bundle.Name</c> + directory trees +
/// extractable (<c>.png</c>/<c>.tga</c>) sharded asset lookups, uploads them to R2, and deletes the temp file.
/// </summary>
public sealed class StreamingHgmmapIndexer(
    R2StorageService r2,
    ILogger<StreamingHgmmapIndexer> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<bool> BuildAndUploadFromCompressedStreamAsync(
        string version,
        Stream compressedManifestStream,
        bool uploadDirectoryTrees = true,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return false;

        var tempPath = Path.Combine(Path.GetTempPath(), $"tianshi-hgmmap-{Guid.NewGuid():N}.bin");
        await using var diskStream = new FileStream(
            tempPath,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 64 * 1024,
            options: FileOptions.Asynchronous | FileOptions.DeleteOnClose);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        logger.LogInformation("StreamingHgmmapIndexer: starting Brotli decompress to /tmp for {version} (trees={trees})...",
            version, uploadDirectoryTrees);

        // 1. Stream-decompress Brotli directly to /tmp disk (zero LOH managed array)
        await using (var brotli = new BrotliStream(compressedManifestStream, CompressionMode.Decompress, leaveOpen: true))
        {
            await brotli.CopyToAsync(diskStream, 64 * 1024, cancellationToken).ConfigureAwait(false);
        }

        await diskStream.FlushAsync(cancellationToken).ConfigureAwait(false);
        var fileLength = diskStream.Length;
        logger.LogInformation("StreamingHgmmapIndexer: decompressed {mb:F1} MiB to /tmp in {ms}ms.",
            fileLength / (1024.0 * 1024.0), sw.ElapsedMilliseconds);

        // 2. Parse only Bundle.Name + AssetInfo records directly via MemoryMappedFile
        // (zero managed heap copy, zero FileStream 64KB buffer thrashing on random string seeks)
        var shardCount = Math.Clamp(r2.Options.BundleShardCount, 16, 256);
        var assetShards = new Dictionary<string, BundleAssetShardEntry>[shardCount];
        for (var i = 0; i < shardCount; i++)
            assetShards[i] = new Dictionary<string, BundleAssetShardEntry>(StringComparer.Ordinal);

        var folderSubFolders = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var folderFiles = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        folderSubFolders[string.Empty] = new HashSet<string>(StringComparer.Ordinal);

        int totalAssets = 0;
        int extractableAssets = 0;

        using (var mmf = MemoryMappedFile.CreateFromFile(
                   diskStream,
                   mapName: null,
                   capacity: fileLength,
                   MemoryMappedFileAccess.Read,
                   HandleInheritability.None,
                   leaveOpen: true))
        using (var seqView = mmf.CreateViewStream(0, fileLength, MemoryMappedFileAccess.Read))
        using (var dataView = mmf.CreateViewStream(0, fileLength, MemoryMappedFileAccess.Read))
        using (var br = new BinaryReader(seqView, System.Text.Encoding.UTF8, leaveOpen: true))
        using (var dataReader = new BinaryReader(dataView, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            if (br.ReadUInt32() != ManifestDataBinary.HEAD1)
                throw new InvalidDataException("Invalid Manifest HEAD1");

            SkipLenUnicodeString(br); // Version

            if (br.ReadUInt32() != ManifestDataBinary.HEAD2)
                throw new InvalidDataException("Invalid Manifest HEAD2");

            SkipLenUnicodeString(br); // Hash
            SkipLenUnicodeString(br); // PerforceCl

            int assetInfoSize = br.ReadInt32();
            long assetInfoAddress = seqView.Position;
            seqView.Seek(assetInfoSize, SeekOrigin.Current);

            int bundleSize = br.ReadInt32();
            seqView.Seek(bundleSize, SeekOrigin.Current);

            int bundleArraySize = br.ReadInt32();
            long bundleArrayAddress = seqView.Position;
            seqView.Seek(bundleArraySize, SeekOrigin.Current);

            long dataAddress = seqView.Position + 4;

            // Read ONLY Bundle.Name (skip Dependencies / DirectReverseDependencies / DirectDependencies arrays!)
            seqView.Position = bundleArrayAddress;
            int bundleCount = br.ReadInt32();
            var bundleNames = new string[bundleCount];

            for (int i = 0; i < bundleCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _ = br.ReadInt32(); // BundleIndex
                int nameOffset = br.ReadInt32();
                seqView.Seek(40, SeekOrigin.Current); // skip 3 dep offsets + flags + hashName + hashVersion + category + padding
                bundleNames[i] = Utils.ReadStringAt(dataReader, dataAddress, nameOffset);
            }

            // Stream AssetInfo records (24 bytes each) sequentially from seqView, strings from dataView
            seqView.Position = assetInfoAddress;
            int assetCapacity = br.ReadInt32();
            seqView.Seek((long)assetCapacity * 8, SeekOrigin.Current); // Skip Buckets
            int assetCount = (int)((assetInfoAddress + assetInfoSize - seqView.Position) / 24);

            for (int i = 0; i < assetCount; i++)
            {
                if ((i & 4095) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                _ = br.ReadInt64(); // PathHashHead
                int pathOffset = br.ReadInt32();
                int bundleIndex = br.ReadInt32();
                int assetSize = br.ReadInt32();
                _ = br.ReadInt32(); // padding

                if (assetSize <= 0 || (uint)bundleIndex >= (uint)bundleCount)
                    continue;

                string assetPath = Utils.ReadCompressStringAt(dataReader, dataAddress, pathOffset);

                totalAssets++;
                if (uploadDirectoryTrees)
                    AddPathToTree(assetPath, folderSubFolders, folderFiles);

                if (ExtractContext.TryGetValue(assetPath.AsSpan(), out var extractContext))
                {
                    var idx = (int)(ShardHash.Fnv1a32(assetPath) % (uint)shardCount);
                    assetShards[idx][assetPath] = new BundleAssetShardEntry(
                        assetPath,
                        bundleNames[bundleIndex],
                        extractContext.Ext);
                    extractableAssets++;
                }
            }
        }

        logger.LogInformation("StreamingHgmmapIndexer: parsed {total} assets ({extractable} extractable) in {ms}ms; uploading {shards} shards...",
            totalAssets, extractableAssets, sw.ElapsedMilliseconds, shardCount);

        // 3. Upload 256 compact asset shards FIRST with high concurrency (tiny JSONs, <30KB each).
        // Upload shard ff.json LAST so it acts as the completion sentinel for EnsureBundleAssetShardsBuiltAsync.
        const int uploadConcurrency = 16;
        await Parallel.ForEachAsync(
            Enumerable.Range(0, shardCount - 1),
            new ParallelOptions { MaxDegreeOfParallelism = uploadConcurrency, CancellationToken = cancellationToken },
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

        var lastShardId = (shardCount - 1).ToString("x2");
        await r2.PutBytesAsync(
            r2.BuildVersionedKey(version, "vfs/bundle/asset-shards", $"{lastShardId}.json"),
            JsonSerializer.SerializeToUtf8Bytes(assetShards[shardCount - 1], JsonOptions),
            "application/json",
            cancellationToken).ConfigureAwait(false);
        assetShards[shardCount - 1].Clear();

        // 4. Optionally upload directory trees & file lists to R2
        if (uploadDirectoryTrees)
        {
            var allFolderKeys = new HashSet<string>(folderSubFolders.Keys, StringComparer.Ordinal);
            foreach (var k in folderFiles.Keys) allFolderKeys.Add(k);

            await Parallel.ForEachAsync(
                allFolderKeys,
                new ParallelOptions { MaxDegreeOfParallelism = uploadConcurrency, CancellationToken = cancellationToken },
                async (folder, ct) =>
                {
                    var folderKey = ShardHash.ComputeFolderKey(folder);
                    if (folderSubFolders.TryGetValue(folder, out var subs))
                    {
                        var arr = subs.OrderBy(static s => s, StringComparer.Ordinal).ToArray();
                        await r2.PutBytesAsync(
                            r2.BuildVersionedKey(version, "vfs/bundle/tree", $"{folderKey}.json"),
                            JsonSerializer.SerializeToUtf8Bytes(arr),
                            "application/json",
                            ct).ConfigureAwait(false);
                    }

                    if (!string.IsNullOrEmpty(folder) && folderFiles.TryGetValue(folder, out var files))
                    {
                        files.Sort(StringComparer.Ordinal);
                        await r2.PutBytesAsync(
                            r2.BuildVersionedKey(version, "vfs/bundle/files", $"{folderKey}.json"),
                            JsonSerializer.SerializeToUtf8Bytes(files),
                            "application/json",
                            ct).ConfigureAwait(false);
                    }
                }).ConfigureAwait(false);

            folderSubFolders.Clear();
            folderFiles.Clear();

            await r2.PutBytesAsync(
                r2.BuildVersionedKey(version, "vfs/bundle/tree", "_ready.json"),
                "{\"ready\":true}"u8.ToArray(),
                "application/json",
                cancellationToken).ConfigureAwait(false);
        }

        logger.LogInformation(
            "Stream-indexed manifest.hgmmap from /tmp for {version}: {total} assets, {extractable} extractable across {shards} shards.",
            version, totalAssets, extractableAssets, shardCount);

        return true;
    }

    private static void SkipLenUnicodeString(BinaryReader br)
    {
        int len = br.ReadInt32();
        if (len > 0)
            br.BaseStream.Seek((long)len * 2, SeekOrigin.Current);
    }

    private static void AddPathToTree(
        string rawPath,
        Dictionary<string, HashSet<string>> folderSubFolders,
        Dictionary<string, List<string>> folderFiles)
    {
        var normalized = rawPath.Replace('\\', '/').TrimStart('/');
        var lastSlash = normalized.LastIndexOf('/');
        if (lastSlash <= 0)
        {
            if (!folderFiles.TryGetValue(string.Empty, out var rootFiles))
            {
                rootFiles = [];
                folderFiles[string.Empty] = rootFiles;
            }
            rootFiles.Add(normalized);
            return;
        }

        var dir = normalized[..lastSlash];
        var file = normalized[(lastSlash + 1)..];
        if (!folderFiles.TryGetValue(dir, out var list))
        {
            list = [];
            folderFiles[dir] = list;
        }
        list.Add(file);

        // Register parent -> child folder links
        var current = dir;
        while (!string.IsNullOrEmpty(current))
        {
            var slash = current.LastIndexOf('/');
            var parent = slash > 0 ? current[..slash] : string.Empty;
            var childName = slash > 0 ? current[(slash + 1)..] : current;

            if (!folderSubFolders.TryGetValue(parent, out var subs))
            {
                subs = new HashSet<string>(StringComparer.Ordinal);
                folderSubFolders[parent] = subs;
            }

            if (!subs.Add(childName))
                break; // Already registered up to root

            current = parent;
        }
    }
}
