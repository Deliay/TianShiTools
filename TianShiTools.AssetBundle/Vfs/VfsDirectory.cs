using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;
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

    private IReadOnlySet<EVFSBlockType> _requiredBlocks = new SortedSet<EVFSBlockType>(
    [
        EVFSBlockType.Audio,
        EVFSBlockType.AudioChinese,
        EVFSBlockType.Lua,
        EVFSBlockType.JsonData,
        EVFSBlockType.Table,
        EVFSBlockType.Bundle,
        EVFSBlockType.BundleManifest,
    ]);
    
    public void Initialize(string? path = null)
    {
        _vfsBlocks.Clear();
        GC.Collect();
        
        path ??= Environment.EndfieldDirectory;
        
        LogInitializingAssetsFromFolderPath(path);

        var vfsDirPersistentPath = Path.Combine(path, "Persistent", "VFS");
        var blockDirList = Directory.EnumerateDirectories(vfsDirPersistentPath);

        foreach (var blockDir in blockDirList)
        {
            LogLoadingVfsBlockBlockdir(blockDir);
            var block = serviceProvider.GetRequiredService<VfsBlock>();
            if (!block.Initialize(path, Path.GetFileName(blockDir))) continue;
            
            block.InitializeFileTree();
            _vfsBlocks.TryAdd(block.Info.blockType, block);
        }
        
        if (!_requiredBlocks.IsSubsetOf(_vfsBlocks.Keys))
            throw new Exception("Missing required blocks");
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
