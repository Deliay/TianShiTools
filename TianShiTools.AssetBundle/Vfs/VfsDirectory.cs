using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsDirectory(ILogger<VfsDirectory> logger, IServiceProvider serviceProvider)
{
    private Dictionary<EVFSBlockType, VfsBlock> _vfsBlocks = [];
    
    public IEnumerable<EVFSBlockType> BlockTypes => _vfsBlocks.Keys;

    public VfsBlock this[EVFSBlockType index] => _vfsBlocks[index];
    
    public bool Contains(EVFSBlockType index) => _vfsBlocks.ContainsKey(index);
    
    public bool TryGetValue(EVFSBlockType index, [NotNullWhen(true)]out VfsBlock? value)
        => _vfsBlocks.TryGetValue(index, out value);
    
    public VfsManifest? Manifest { get; private set; }
    public string Dir { get; private set; }
    
    public void InitializeAsync(string path)
    {
        Dir = path;
        var vfsDirPath = Path.Combine(path, "VFS");
        var blockDirList = Directory.EnumerateDirectories(vfsDirPath);

        foreach (var blockDir in blockDirList)
        {
            LogLoadingVfsBlockBlockdir(blockDir);
            var block = serviceProvider.GetRequiredService<VfsBlock>();
            block.Initialize(blockDir);
            _vfsBlocks.Add(block.Info.blockType, block);
        }

        if (!TryGetValue(EVFSBlockType.BundleManifest, out var manifestBlock) 
            || !manifestBlock.TryGetFile("Data/Bundles/Windows/manifest.hgmmap", out var manifestFile)) return;
        
        LogLoadingManifest(path);
        using var stream = manifestBlock.OpenReadStream(manifestFile);
        Manifest = VfsManifest.Of(ManifestDataBinary.ReadFromVfsStream(stream));
    }

    [LoggerMessage(LogLevel.Information, "Loading VFS block: {blockDir}")]
    partial void LogLoadingVfsBlockBlockdir(string blockDir);

    [LoggerMessage(LogLevel.Information, "Loading bundle manifest for vfs {path}")]
    partial void LogLoadingManifest(string path);
}
