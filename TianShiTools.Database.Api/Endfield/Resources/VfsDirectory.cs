using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;

namespace TianShiTools.Database.Api.Endfield.Resources;

public class VfsDirectory
{
    private Dictionary<EVFSBlockType, VfsBlock> _vfsBlocks = [];
    
    public IEnumerable<EVFSBlockType> BlockTypes => _vfsBlocks.Keys;

    public VfsBlock this[EVFSBlockType index] => _vfsBlocks[index];
    
    public bool Contains(EVFSBlockType index) => _vfsBlocks.ContainsKey(index);
    
    public bool TryGetValue(EVFSBlockType index, [NotNullWhen(true)]out VfsBlock? value)
        => _vfsBlocks.TryGetValue(index, out value);
    
    public VfsManifest? Manifest { get; private set; }
    public string Dir { get; private set; }
    
    public static async ValueTask<VfsDirectory> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        var vfsDir = new VfsDirectory
        {
            Dir = path
        };
        var vfsDirPath = Path.Combine(path, "VFS");
        var blockDirList = Directory.EnumerateDirectories(vfsDirPath);

        foreach (var blockDir in blockDirList)
        {
            if (!VfsBlock.TryLoad(blockDir, out var vfsBlock)) continue;
            
            vfsDir._vfsBlocks.Add(vfsBlock.Info.blockType, vfsBlock);
        }

        if (!vfsDir.TryGetValue(EVFSBlockType.BundleManifest, out var manifestBlock) 
            || !manifestBlock.TryGetFile("Data/Bundles/Windows/manifest.hgmmap", out var manifestFile)) return vfsDir;

        await using var stream = manifestBlock.OpenReadStream(manifestFile);
        vfsDir.Manifest = VfsManifest.Of(ManifestDataBinary.ReadFromVfsStream(stream));

        return vfsDir;
    }
}
