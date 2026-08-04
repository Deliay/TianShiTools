using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;
using BydTools.VFS.Pck;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsDirectory(ILogger<VfsDirectory> logger, IServiceProvider serviceProvider)
{
    private ConcurrentDictionary<EVFSBlockType, VfsBlock> _vfsBlocks = [];
    
    public IEnumerable<EVFSBlockType> BlockTypes => _vfsBlocks.Keys;

    public VfsBlock this[EVFSBlockType index] => _vfsBlocks[index];
    
    public bool Contains(EVFSBlockType index) => _vfsBlocks.ContainsKey(index);
    
    public bool TryGetValue(EVFSBlockType index, [NotNullWhen(true)]out VfsBlock? value)
        => _vfsBlocks.TryGetValue(index, out value);
    
    public VfsManifest? Manifest { get; private set; }
    
    public void Initialize(string? path = null)
    {
        _vfsBlocks.Clear();
        GC.Collect();
        
        path ??= Environment.EndfieldDirectory;
        
        LogInitializingAssetsFromFolderPath(path);

        var vfsDirPersistentPath = Path.Combine(path, "Persistent", "VFS");
        var blockDirList = Directory.EnumerateDirectories(vfsDirPersistentPath);

        Parallel.ForEach(blockDirList,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 4) },
            (blockDir) =>
            {
                LogLoadingVfsBlockBlockdir(blockDir);
                var block = serviceProvider.GetRequiredService<VfsBlock>();
                block.Initialize(path, Path.GetFileName(blockDir));
                block.InitializeFileTree();
                _vfsBlocks.TryAdd(block.Info.blockType, block);
            });
    }

    public void InitializeBundle()
    {
        if (!TryGetValue(EVFSBlockType.BundleManifest, out var manifestBlock) 
            || !manifestBlock.TryGetFile("Data/Bundles/Windows/manifest.hgmmap", out var manifestFile)) return;
        
        LogLoadingManifest();
        using var stream = manifestBlock.OpenVfsExtractStream(manifestFile);
        Manifest = VfsManifest.Of(ManifestDataBinary.ReadFromVfsStream(stream));
    }

    [LoggerMessage(LogLevel.Information, "Initializing assets from folder {path}")]
    partial void LogInitializingAssetsFromFolderPath(string path);
    
    [LoggerMessage(LogLevel.Information, "Loading VFS block: {blockDir}")]
    partial void LogLoadingVfsBlockBlockdir(string blockDir);

    [LoggerMessage(LogLevel.Information, "Loading bundle manifest")]
    partial void LogLoadingManifest();
}
