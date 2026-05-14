using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace TianShiTools.AssetBundle.Vfs;

public class VfsManifest
{
    private VfsManifest() {}
    
    private IReadOnlyDictionary<string, AssetInfo> _assets = null!;
    private SortedDictionary<string, HashSet<string>> _treeFolder = [];
    private SortedDictionary<string, HashSet<string>> _treeFiles = [];
    private IReadOnlyList<Bundle> _bundles = null!;

    public static VfsManifest Of(ManifestScheme scheme)
    {
        var manifest = new VfsManifest
        {
            _bundles = scheme.Bundles,
        };
        Dictionary<string, AssetInfo> _tempAssets = [];
        manifest._treeFolder.Add(string.Empty, []);
        foreach (var assetInfo in scheme.Assets.Where(a => a.AssetSize > 0))
        {
            _tempAssets.Add(assetInfo.Path, assetInfo);
            var dir = Path.GetDirectoryName(assetInfo.Path);
            if (!manifest._treeFiles.TryGetValue(dir, out var files)) manifest._treeFiles.Add(dir, files = []);
            files.Add(assetInfo.Path);
            
            var folder = dir;
            var parent = Path.GetDirectoryName(dir) ?? string.Empty;
            while (parent != string.Empty)
            {
                if (!manifest._treeFolder.TryGetValue(parent, out var parentDirs)) manifest._treeFolder.Add(parent, parentDirs = []);
                parentDirs.Add(folder);
                
                folder = parent;
                parent = Path.GetDirectoryName(parent) ?? string.Empty;
            }
            manifest._treeFolder[string.Empty].Add(folder);
        }

        manifest._assets = _tempAssets;

        return manifest;
    }

    public IEnumerable<string> GetFolders(string path = "")
    {
        return _treeFolder.TryGetValue(path, out var folders) ? folders : [];
    }

    public IEnumerable<string> GetFiles(string path = "")
    {
        return _treeFiles.TryGetValue(path, out var files) ? files : [];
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
