using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace TianShiTools.AssetBundle.Vfs;

public class VfsManifest
{
    private VfsManifest() {}

    private FrozenDictionary<string, AssetInfo> _assets = null!;
    private readonly FileTree tree = new();
    private IReadOnlyList<Bundle> _bundles = null!;

    public static VfsManifest Of(ManifestScheme scheme)
    {
        var manifest = new VfsManifest
        {
            _bundles = scheme.Bundles,
        };
        var tempAssets = new Dictionary<string, AssetInfo>(scheme.Assets.Count, StringComparer.Ordinal);
        foreach (var assetInfo in scheme.Assets)
        {
            if (assetInfo.AssetSize <= 0)
                continue;

            manifest.tree.Add(assetInfo.Path);
            tempAssets.Add(assetInfo.Path, assetInfo);
        }

        manifest._assets = tempAssets.ToFrozenDictionary(StringComparer.Ordinal);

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
        return _assets.TryGetValue(path, out info);
    }

    public bool TryGetFileBundleInfo(AssetInfo assetInfo, [NotNullWhen(true)]out Bundle? bundle)
    {
        if ((uint)assetInfo.BundleIndex >= (uint)_bundles.Count)
        {
            bundle = null;
            return false;
        }
        bundle = _bundles[assetInfo.BundleIndex];
        return true;
    }

    public IEnumerable<string> SearchFiles(Regex regex, string? suffix)
    {
        return tree.SearchFiles(regex, suffix);
    }

    public IEnumerable<string> Files => _assets.Keys;
}
