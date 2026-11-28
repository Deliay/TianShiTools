using System.Collections.Concurrent;
using System.Collections.Frozen;
using BydTools.VFS;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsBlock(ILogger<VfsBlock> logger)
{
    private VFBlockMainInfo _blockMainInfo = null!;

    public VFBlockMainInfo Info => _blockMainInfo;

    private FrozenDictionary<string, FVFBlockFileInfo> _files = FrozenDictionary<string, FVFBlockFileInfo>.Empty;
    private readonly ConcurrentDictionary<string, string> _resolvedPaths = new(StringComparer.Ordinal);
    private readonly Lock _treeLock = new();
    private FileTree? _tree;

    public FileTree Tree
    {
        get
        {
            var tree = Volatile.Read(ref _tree);
            if (tree is not null)
                return tree;

            lock (_treeLock)
            {
                tree = _tree;
                if (tree is not null)
                    return tree;

                tree = new FileTree();
                tree.AddRange(_files.Keys);
                Volatile.Write(ref _tree, tree);
                return tree;
            }
        }
    }

    public string PersistentDirectory { get; private set; } = string.Empty;
    public string StreamingAssetsDirectory { get; private set; } = string.Empty;

    public string GetTargetFilePath(string fileName)
    {
        return _resolvedPaths.GetOrAdd(fileName, static (name, self) =>
        {
            var persistentPath = Path.Combine(self.PersistentDirectory, name);
            return File.Exists(persistentPath)
                ? persistentPath
                : Path.Combine(self.StreamingAssetsDirectory, name);
        }, this);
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

    public async Task<bool> InitializeAsync(string basePath, string blockPath, CancellationToken cancellationToken = default)
    {
        try
        {
            await InitializeCoreAsync(basePath, blockPath, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to initialize VFS block {blockPath}", blockPath);
            return false;
        }
    }

    private void InitializeCore(string basePath, string blockPath)
    {
        var blcFilePath = PrepareDirectoriesAndBlcPath(basePath, blockPath);
        var innerBlock = VfsReader.DecryptBlc(blcFilePath, VFSDefine.DefaultChaChaKey);
        IndexBlock(innerBlock);
    }

    private async Task InitializeCoreAsync(string basePath, string blockPath, CancellationToken cancellationToken)
    {
        var blcFilePath = PrepareDirectoriesAndBlcPath(basePath, blockPath);
        var innerBlock = await VfsReader.DecryptBlcAsync(blcFilePath, VFSDefine.DefaultChaChaKey, cancellationToken)
            .ConfigureAwait(false);
        IndexBlock(innerBlock);
    }

    private string PrepareDirectoriesAndBlcPath(string basePath, string blockPath)
    {
        _resolvedPaths.Clear();
        Volatile.Write(ref _tree, null);

        PersistentDirectory = Path.Combine(basePath, "Persistent", "VFS", blockPath);
        StreamingAssetsDirectory = Path.Combine(basePath, "StreamingAssets", "VFS", blockPath);

        var blcFilePath = GetTargetFilePath($"{blockPath}.blc");
        if (!File.Exists(blcFilePath)) throw new FileNotFoundException(blcFilePath);
        return blcFilePath;
    }

    private void IndexBlock(VFBlockMainInfo innerBlock)
    {
        LogStartingReadFileListFromVfsBlockBlocktype(innerBlock.blockType);

        _blockMainInfo = innerBlock;

        var totalFiles = 0;
        foreach (var chunk in innerBlock.allChunks)
            totalFiles += chunk.files.Length;

        var files = new Dictionary<string, FVFBlockFileInfo>(totalFiles, StringComparer.Ordinal);
        foreach (var chunk in innerBlock.allChunks)
        {
            foreach (var file in chunk.files)
            {
                files.Add(file.fileName, file);
            }
        }

        _files = files.ToFrozenDictionary(StringComparer.Ordinal);

        LogCountFilesInBlockBlocktypeWasIndexed(_files.Count, innerBlock.blockType);
    }

    public IEnumerable<string> Files => _files.Keys;

    public bool TryGetFile(string fullPath, out FVFBlockFileInfo file)
        => _files.TryGetValue(fullPath, out file);

    public bool TryGetFile(Predicate<string> fullPath, out FVFBlockFileInfo file)
    {
        foreach (var pair in _files)
        {
            if (fullPath(pair.Key))
            {
                file = pair.Value;
                return true;
            }
        }

        file = default;
        return false;
    }

    [LoggerMessage(LogLevel.Information, "Starting read file list from VFS block {blockType}")]
    partial void LogStartingReadFileListFromVfsBlockBlocktype(EVFSBlockType blockType);

    [LoggerMessage(LogLevel.Information, "{count} files in block:{blockType} was indexed.")]
    partial void LogCountFilesInBlockBlocktypeWasIndexed(int count, EVFSBlockType blockType);
}
