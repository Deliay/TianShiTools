using BydTools.VFS;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsBlock(ILogger<VfsBlock> logger)
{
    private VFBlockMainInfo _blockMainInfo = null!;

    public VFBlockMainInfo Info => _blockMainInfo;

    private IReadOnlyDictionary<string, FVFBlockFileInfo> _files = null!;

    public FileTree Tree
    {
        get
        {
            field ??= [..Files];

            return field;
        }
    } = null;

    public string PersistentDirectory { get; private set; }
    public string StreamingAssetsDirectory { get; private set; }

    public string GetTargetFilePath(string fileName)
    {
        return Path.Combine(File.Exists(Path.Combine(PersistentDirectory, fileName))
            ? PersistentDirectory
            : StreamingAssetsDirectory, fileName);
    }

    public bool ContainsKey(string key) => _files.ContainsKey(key);

    public void InitializeFileTree()
    {
        _ = Tree;
    }

    public bool Initialize(string basePath, string blockPath)
    {
        try
        {
            InitializeCore(basePath, blockPath);
            return true;    
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to initialize VFS block {blockPath}", blockPath);
            return false;
        }
    }
    
    private void InitializeCore(string basePath, string blockPath)
    {
        PersistentDirectory = Path.Combine(basePath, "Persistent", "VFS", blockPath);
        StreamingAssetsDirectory = Path.Combine(basePath, "StreamingAssets", "VFS", blockPath);

        var blcFilePath = GetTargetFilePath($"{blockPath}.blc");
        if (!File.Exists(blcFilePath)) throw new FileNotFoundException(blcFilePath);

        var innerBlock = VfsReader.DecryptBlc(blcFilePath, VFSDefine.DefaultChaChaKey);

        LogStartingReadFileListFromVfsBlockBlocktype(innerBlock.blockType);

        _blockMainInfo = innerBlock;
        _files = innerBlock.allChunks.SelectMany((c) => c.files)
            .ToDictionary(k => k.fileName, v => v);

        LogCountFilesInBlockBlocktypeWasIndexed(_files.Count, innerBlock.blockType);
    }

    public IEnumerable<string> Files => _files.Keys;

    public bool TryGetFile(string fullPath, out FVFBlockFileInfo file)
        => _files.TryGetValue(fullPath, out file);

    public bool TryGetFile(Predicate<string> fullPath, out FVFBlockFileInfo file)
    {
        var filePair = _files.FirstOrDefault((pair) => fullPath(pair.Key));
        if (filePair.Key is null)
        {
            file = default;
            return false;
        }

        file = filePair.Value;
        return true;
    }

    [LoggerMessage(LogLevel.Information, "Starting read file list from VFS block {blockType}")]
    partial void LogStartingReadFileListFromVfsBlockBlocktype(EVFSBlockType blockType);

    [LoggerMessage(LogLevel.Information, "{count} files in block:{blockType} was indexed.")]
    partial void LogCountFilesInBlockBlocktypeWasIndexed(int count, EVFSBlockType blockType);
}