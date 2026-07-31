using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace TianShiTools.AssetBundle.Vfs;

public class VfsManifest
{
    private VfsManifest() {}
    
    private IReadOnlyDictionary<string, AssetInfo> _assets = null!;
    private readonly FileTree tree = new();
    private IReadOnlyList<Bundle> _bundles = null!;

    public static VfsManifest Of(ManifestScheme scheme)
    {
        var manifest = new VfsManifest
        {
            _bundles = scheme.Bundles,
        };
        Dictionary<string, AssetInfo> tempAssets = [];
        foreach (var assetInfo in scheme.Assets.Where(a => a.AssetSize > 0))
        {
            manifest.tree.AddFile(assetInfo.Path);
            tempAssets.Add(assetInfo.Path, assetInfo);
        }

        manifest._assets = tempAssets;

        return manifest;
    }

    public IEnumerable<string> GetFolders(string path = FileTree.Root)
    {
        return tree.GetFolders(path);
    }

    public IEnumerable<string> GetFiles(string path = FileTree.Root)
    {
        return tree.GetFiles(path);
    }

    public bool TryGetAssetInfo(string path, [NotNullWhen(true)]out AssetInfo? info)
    {
        if (!_assets.TryGetValue(path, out var assetInfo))
        {
            info = null;
            return false;
        }
        
        info = _assets[path];
        return true;
    }
    
    public bool TryGetFileBundleInfo(AssetInfo assetInfo, [NotNullWhen(true)]out Bundle? bundle)
    {
        if (assetInfo.BundleIndex >= _bundles.Count)
        {
            bundle = null;
            return false;
        }
        bundle = _bundles[assetInfo.BundleIndex];
        return true;
    }

    public IEnumerable<string> SearchFiles(Regex regex, string? suffix)
    {
        return Files.Where(f => regex.IsMatch(f) && (suffix is null || f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)));
    } 
    
    public IEnumerable<string> Files => _assets.Keys;
}
