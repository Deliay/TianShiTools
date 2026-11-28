using System.Collections.Frozen;
using BydTools.Utils;
using BydTools.Utils.Extensions;
using BydTools.VFS.CriUsm;
using BydTools.VFS.PostProcessors;

namespace BydTools.VFS;

/// <summary>
/// Extracts files from VFS blocks with pluggable post-processing.
/// </summary>
public class VFSDumper : IVFSDumper
{
    private readonly ILogger _logger;
    private readonly IReadOnlyDictionary<EVFSBlockType, IPostProcessor> _postProcessors;
    private readonly byte[] _chaChaKey;

    public VFSDumper(
        ILogger logger,
        IReadOnlyDictionary<EVFSBlockType, IPostProcessor> postProcessors,
        byte[]? customKey = null
    )
    {
        _logger = logger;
        _postProcessors = postProcessors;
        _chaChaKey = customKey ?? VFSDefine.DefaultChaChaKey;
    }

    private static readonly FrozenDictionary<EVFSBlockType, string> blockHashMap = new Dictionary<
        EVFSBlockType,
        string
    >
    {
        { EVFSBlockType.InitAudio, "07A1BB91" },
        { EVFSBlockType.InitBundle, "0CE8FA57" },
        { EVFSBlockType.BundleManifest, "1CDDBF1F" },
        { EVFSBlockType.InitialExtendData, "3C9D9D2D" },
        { EVFSBlockType.Audio, "24ED34CF" },
        { EVFSBlockType.Bundle, "7064D8E2" },
        { EVFSBlockType.DynamicStreaming, "23D53F5D" },
        { EVFSBlockType.Table, "42A8FCA6" },
        { EVFSBlockType.Video, "55FC21C6" },
        { EVFSBlockType.IV, "A63D7E6A" },
        { EVFSBlockType.Streaming, "C3442D43" },
        { EVFSBlockType.JsonData, "775A31D1" },
        { EVFSBlockType.Lua, "19E3AE45" },
        { EVFSBlockType.IFixPatchOut, "DAFE52C9" },
        { EVFSBlockType.ExtendData, "D6E622F7" },
        { EVFSBlockType.AudioChinese, "E1E7D7CE" },
        { EVFSBlockType.AudioEnglish, "A31457D0" },
        { EVFSBlockType.AudioJapanese, "F668D4EE" },
        { EVFSBlockType.AudioKorean, "E9D31017" },
        { EVFSBlockType.AuditAudio, "1EBAF5C6" },
        { EVFSBlockType.AuditDynamicStreaming, "B9358E30" },
        { EVFSBlockType.AuditIV, "06223FE2" },
        { EVFSBlockType.AuditStreaming, "6432320A" },
        { EVFSBlockType.AuditVideo, "2E6CE44D" },
        { EVFSBlockType.HotfixAudio, "F151B649" },
        { EVFSBlockType.Terrain, "F151B649" }
    }.ToFrozenDictionary();

    public static IReadOnlyDictionary<EVFSBlockType, string> BlockHashMap => blockHashMap;

    private VFBlockMainInfo ReadBlockInfo(string streamingAssetsPath, EVFSBlockType blockType) =>
        VfsReader.ReadBlockInfo(streamingAssetsPath, blockType, _chaChaKey);

    private byte[] ReadFileData(FileStream chunkFs, in FVFBlockFileInfo file, int version) =>
        VfsReader.ReadFileData(chunkFs, file, version, _chaChaKey);

    public void DumpAssetByType(
        string streamingAssetsPath,
        EVFSBlockType dumpAssetType,
        string outputDir
    )
    {
        _logger.Info("--- {0} ({1}) ---", dumpAssetType, (byte)dumpAssetType);

        var vfBlockMainInfo = ReadBlockInfo(streamingAssetsPath, dumpAssetType);
        var hashName = blockHashMap[dumpAssetType];
        var blockDir = Path.Combine(streamingAssetsPath, hashName);

        LogFileTypeSummary(vfBlockMainInfo);
        DumpBlockInfo(vfBlockMainInfo);

        var createdDirs = new HashSet<string>(StringComparer.Ordinal);
        _logger.Info($"Extracting {dumpAssetType}...");

        _postProcessors.TryGetValue(dumpAssetType, out var processor);
        if (processor is not null)
            _logger.Info($"Using {processor.GetType().Name} as processor");

        int extractedCount = 0;
        var chunks = vfBlockMainInfo.allChunks;
        for (int c = 0; c < chunks.Length; c++)
        {
            ref readonly var chunk = ref chunks[c];
            var chunkMd5Name =
                chunk.md5Name.ToHexStringLittleEndian() + FVFBlockChunkInfo.FILE_EXTENSION;
            var chunkFilePath = Path.Combine(blockDir, chunkMd5Name);

            if (!File.Exists(chunkFilePath))
            {
                if (_logger.IsVerboseEnabled)
                    _logger.Verbose($"  Chunk file not found: {chunkMd5Name}");
                continue;
            }

            using var chunkFs = File.OpenRead(chunkFilePath);
            var files = chunk.files;
            for (int f = 0; f < files.Length; f++)
            {
                ref readonly var file = ref files[f];
                chunkFs.Seek(file.offset, SeekOrigin.Begin);
                var fileData = ReadFileData(chunkFs, in file, vfBlockMainInfo.version);

                var fileName = ResolveFileName(in file, dumpAssetType, fileData);
                var filePath = Path.Combine(outputDir, fileName);
                EnsureOutputDirectory(filePath, createdDirs);

                if (processor != null)
                {
                    if (processor is IPostProcessorWithVFSInfo vfsProcessor)
                    {
                        if (vfsProcessor.TryProcess(vfBlockMainInfo, chunk, file, fileData, filePath))
                            extractedCount++;
                    }
                    else
                    {
                        if (processor.TryProcess(fileData, filePath))
                            extractedCount++;
                    }
                    continue;
                }

                File.WriteAllBytes(filePath, fileData);
                extractedCount++;
            }

            if (_logger.IsVerboseEnabled)
            {
                _logger.Verbose(
                    "  Dumped {0} file(s) from chunk {1}",
                    chunk.files.Length,
                    chunkMd5Name
                );
            }
        }

        _logger.Info($"Done, {extractedCount} files extracted.");
    }

    public async Task DumpAssetByTypeAsync(
        string streamingAssetsPath,
        EVFSBlockType dumpAssetType,
        string outputDir,
        CancellationToken cancellationToken = default
    )
    {
        _logger.Info("--- {0} ({1}) ---", dumpAssetType, (byte)dumpAssetType);

        var vfBlockMainInfo = await VfsReader
            .ReadBlockInfoAsync(streamingAssetsPath, dumpAssetType, _chaChaKey, cancellationToken)
            .ConfigureAwait(false);
        var hashName = blockHashMap[dumpAssetType];
        var blockDir = Path.Combine(streamingAssetsPath, hashName);

        LogFileTypeSummary(vfBlockMainInfo);
        DumpBlockInfo(vfBlockMainInfo);

        var createdDirs = new HashSet<string>(StringComparer.Ordinal);
        _logger.Info($"Extracting {dumpAssetType}...");

        _postProcessors.TryGetValue(dumpAssetType, out var processor);
        if (processor is not null)
            _logger.Info($"Using {processor.GetType().Name} as processor");

        int extractedCount = 0;
        var chunks = vfBlockMainInfo.allChunks;
        for (int c = 0; c < chunks.Length; c++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = chunks[c];
            var chunkMd5Name =
                chunk.md5Name.ToHexStringLittleEndian() + FVFBlockChunkInfo.FILE_EXTENSION;
            var chunkFilePath = Path.Combine(blockDir, chunkMd5Name);

            if (!File.Exists(chunkFilePath))
            {
                if (_logger.IsVerboseEnabled)
                    _logger.Verbose($"  Chunk file not found: {chunkMd5Name}");
                continue;
            }

            await using var chunkFs = new FileStream(
                chunkFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 64 * 1024,
                FileOptions.Asynchronous
            );

            var files = chunk.files;
            for (int f = 0; f < files.Length; f++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = files[f];
                chunkFs.Seek(file.offset, SeekOrigin.Begin);
                var fileData = await VfsReader
                    .ReadFileDataAsync(chunkFs, file, vfBlockMainInfo.version, _chaChaKey, cancellationToken)
                    .ConfigureAwait(false);

                var fileName = ResolveFileName(in file, dumpAssetType, fileData);
                var filePath = Path.Combine(outputDir, fileName);
                EnsureOutputDirectory(filePath, createdDirs);

                if (processor != null)
                {
                    if (processor is IPostProcessorWithVFSInfo vfsProcessor)
                    {
                        if (
                            await vfsProcessor
                                .TryProcessAsync(vfBlockMainInfo, chunk, file, fileData, filePath, cancellationToken)
                                .ConfigureAwait(false)
                        )
                            extractedCount++;
                    }
                    else
                    {
                        if (
                            await processor
                                .TryProcessAsync(fileData, filePath, cancellationToken)
                                .ConfigureAwait(false)
                        )
                            extractedCount++;
                    }
                    continue;
                }

                await File.WriteAllBytesAsync(filePath, fileData, cancellationToken).ConfigureAwait(false);
                extractedCount++;
            }

            if (_logger.IsVerboseEnabled)
            {
                _logger.Verbose(
                    "  Dumped {0} file(s) from chunk {1}",
                    chunk.files.Length,
                    chunkMd5Name
                );
            }
        }

        _logger.Info($"Done, {extractedCount} files extracted.");
    }

    private string ResolveFileName(in FVFBlockFileInfo file, EVFSBlockType dumpAssetType, byte[] fileData)
    {
        var fileName = file.fileName;
        if (string.IsNullOrEmpty(fileName) && dumpAssetType == EVFSBlockType.Video)
        {
            var usmName = UsmNameReader.TryGetName(fileData) ?? $"{file.fileNameHash:X16}.usm";
            fileName = $"Video/{usmName}";
            if (_logger.IsVerboseEnabled)
                _logger.Verbose("    Recovered USM name: {0}", fileName);
        }
        return fileName;
    }

    private void EnsureOutputDirectory(string filePath, HashSet<string> createdDirs)
    {
        var fileDir = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(fileDir) || !createdDirs.Add(fileDir))
            return;

        if (!Directory.Exists(fileDir))
        {
            Directory.CreateDirectory(fileDir);
            _logger.Info($"  Created directory: {fileDir}");
        }
    }

    private void LogFileTypeSummary(VFBlockMainInfo vfBlockMainInfo)
    {
        var fileTypeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int totalFiles = 0;
        var chunks = vfBlockMainInfo.allChunks;
        for (int c = 0; c < chunks.Length; c++)
        {
            var files = chunks[c].files;
            totalFiles += files.Length;
            for (int f = 0; f < files.Length; f++)
            {
                var ext = Path.GetExtension(files[f].fileName);
                if (string.IsNullOrEmpty(ext))
                    ext = "(no extension)";
                else
                    ext = ext.ToLowerInvariant();
                fileTypeCounts.TryGetValue(ext, out var count);
                fileTypeCounts[ext] = count + 1;
            }
        }

        var typeDetails = string.Join(", ", fileTypeCounts.Select(kvp => $"{kvp.Value} {kvp.Key}"));
        _logger.Info($"Found {totalFiles} files ({typeDetails})");
    }

    private void DumpBlockInfo(VFBlockMainInfo info)
    {
        if (!_logger.IsVerboseEnabled)
            return;

        _logger.Verbose("========== BLC INFO ==========");
        _logger.Verbose("GroupCfgName   : {0}", info.groupCfgName);
        _logger.Verbose("GroupCfgHash   : {0}", info.groupCfgHashName);
        _logger.Verbose("Version        : {0}", info.version);
        _logger.Verbose("BlockType      : {0} ({1})", info.blockType, (byte)info.blockType);
        _logger.Verbose("FileInfoNum    : {0}", info.groupFileInfoNum);
        _logger.Verbose("ChunksLength   : {0}", info.groupChunksLength);
        _logger.Verbose("ChunksCount    : {0}", info.allChunks.Length);
        _logger.Verbose("------------------------------");

        for (int i = 0; i < info.allChunks.Length; i++)
        {
            ref readonly var chunk = ref info.allChunks[i];
            _logger.Verbose("Chunk #{0}:", i);
            _logger.Verbose("  md5Name      : {0}", chunk.md5Name.ToHexStringLittleEndian());
            _logger.Verbose("  contentMD5   : {0}", chunk.contentMD5.ToHexStringLittleEndian());
            _logger.Verbose("  length       : {0}", chunk.length);
            _logger.Verbose("  blockType    : {0} ({1})", chunk.blockType, (byte)chunk.blockType);
            _logger.Verbose("  fileTag      : {0} ({1})", chunk.fileTag, (byte)chunk.fileTag);
            _logger.Verbose("  filesCount   : {0}", chunk.files.Length);

            for (int j = 0; j < chunk.files.Length; j++)
            {
                ref readonly var file = ref chunk.files[j];
                _logger.Verbose("    File #{0}:", j);
                _logger.Verbose("      name        : {0}", file.fileName);
                _logger.Verbose("      nameHash    : 0x{0:X16}", file.fileNameHash);
                _logger.Verbose(
                    "      chunkMD5    : {0}",
                    file.fileChunkMD5Name.ToHexStringLittleEndian()
                );
                _logger.Verbose(
                    "      dataMD5     : {0}",
                    file.fileDataMD5.ToHexStringLittleEndian()
                );
                _logger.Verbose("      offset      : {0}", file.offset);
                _logger.Verbose("      len         : {0}", file.len);
                _logger.Verbose(
                    "      blockType   : {0} ({1})",
                    file.blockType,
                    (byte)file.blockType
                );
                _logger.Verbose("      useEncrypt  : {0}", file.bUseEncrypt);
                if (file.bUseEncrypt)
                    _logger.Verbose("      ivSeed      : {0}", file.ivSeed);
                _logger.Verbose("      fileTag     : {0} ({1})", file.fileTag, (byte)file.fileTag);
            }

            _logger.Verbose("------------------------------");
        }

        _logger.Verbose("======== END BLC INFO ========");
    }

    public void DebugScanBlocks(string streamingAssetsPath)
    {
        _logger.Info("Debug: scanning all block declarations under {0}", streamingAssetsPath);
        _logger.Info("");

        var dirs = Directory.GetDirectories(streamingAssetsPath);
        if (dirs.Length == 0)
        {
            _logger.Info("No subdirectories found.");
            return;
        }

        Array.Sort(dirs, StringComparer.Ordinal);
        int found = 0;
        var blockTypeMap = new Dictionary<string, string>();

        foreach (var dir in dirs)
        {
            var dirName = Path.GetFileName(dir);
            var blcPath = Path.Combine(dir, dirName + ".blc");

            if (!File.Exists(blcPath))
            {
                if (_logger.IsVerboseEnabled)
                    _logger.Verbose("  [{0}] No BLC file found, skipping.", dirName);
                continue;
            }

            try
            {
                var info = VfsReader.DecryptBlc(blcPath, _chaChaKey);

                var blockTypeByte = (byte)info.blockType;
                var typeLabel = Enum.IsDefined(info.blockType)
                    ? $"{info.blockType} ({blockTypeByte})"
                    : $"Unknown ({blockTypeByte})";

                _logger.Info(
                    "  [{0}] groupCfgName = {1}  |  blockType = {2}  |  chunks = {3}  |  files = {4}",
                    dirName,
                    info.groupCfgName,
                    typeLabel,
                    info.allChunks.Length,
                    info.groupFileInfoNum
                );

                blockTypeMap[info.groupCfgName] = dirName;
                DumpBlockInfo(info);
                found++;
            }
            catch (Exception ex)
            {
                _logger.Error("  [{0}] Failed to parse BLC: {1}", dirName, ex.Message);
            }
        }

        _logger.Info("");
        _logger.Info(
            "Debug: found {0} block declaration(s) in {1} subdirectories.",
            found,
            dirs.Length
        );

        if (blockTypeMap.Count > 0)
        {
            _logger.Info("");
            _logger.Info("Block type mapping (groupCfgName -> directory hash):");
            foreach (var (name, hash) in blockTypeMap.OrderBy(kv => kv.Key))
                _logger.Info("  {0} -> {1}", name, hash);
        }
    }
}
