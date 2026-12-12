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
    public string BlockHash { get; private set; } = string.Empty;
    public IVfsFileSource? FileSource { get; private set; }

    public string GetTargetFilePath(string fileName)
    {
        if (FileSource is DiskVfsFileSource diskSource)
        {
            return diskSource.ResolveFilePath(BlockHash, fileName);
        }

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
        => Initialize(new DiskVfsFileSource(basePath), blockPath);

    public bool Initialize(IVfsFileSource fileSource, string blockHash)
    {
        try
        {
            InitializeCore(fileSource, blockHash);
            return true;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to initialize VFS block {blockPath}", blockHash);
            return false;
        }
    }

    public Task<bool> InitializeAsync(string basePath, string blockPath, CancellationToken cancellationToken = default)
        => InitializeAsync(new DiskVfsFileSource(basePath), blockPath, cancellationToken);

    public async Task<bool> InitializeAsync(IVfsFileSource fileSource, string blockHash, CancellationToken cancellationToken = default)
    {
        try
        {
            await InitializeCoreAsync(fileSource, blockHash, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to initialize VFS block {blockPath}", blockHash);
            return false;
        }
    }

    private void InitializeCore(IVfsFileSource fileSource, string blockHash)
    {
        PrepareState(fileSource, blockHash);
        var blcFileName = $"{blockHash}.blc";
        var blcBytes = fileSource.ReadAllBytes(blockHash, blcFileName);
        var innerBlock = VfsReader.DecryptBlcBuffer(blcBytes, blcFileName, VFSDefine.DefaultChaChaKey);
        IndexBlock(innerBlock);
    }

    private async Task InitializeCoreAsync(IVfsFileSource fileSource, string blockHash, CancellationToken cancellationToken)
    {
        PrepareState(fileSource, blockHash);
        var blcFileName = $"{blockHash}.blc";
        var blcBytes = await fileSource.ReadAllBytesAsync(blockHash, blcFileName, cancellationToken)
            .ConfigureAwait(false);
        var innerBlock = VfsReader.DecryptBlcBuffer(blcBytes, blcFileName, VFSDefine.DefaultChaChaKey);
        IndexBlock(innerBlock);
    }

    private void PrepareState(IVfsFileSource fileSource, string blockHash)
    {
        _resolvedPaths.Clear();
        Volatile.Write(ref _tree, null);

        FileSource = fileSource;
        BlockHash = blockHash;

        if (fileSource is DiskVfsFileSource diskSource)
        {
            PersistentDirectory = Path.Combine(diskSource.BasePath, "Persistent", "VFS", blockHash);
            StreamingAssetsDirectory = Path.Combine(diskSource.BasePath, "StreamingAssets", "VFS", blockHash);
        }
        else
        {
            PersistentDirectory = string.Empty;
            StreamingAssetsDirectory = string.Empty;
        }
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
