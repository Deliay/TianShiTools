using System.Text.Json.Serialization;

public enum RootCategory : byte
{
    Main = 0,
    Initial = 1,
    E_Num = 2
}

public class Bundle
{
    public int BundleIndex { get; set; }
    public string Name { get; set; }
    public int[] Dependencies { get; set; }
    public int[] DirectReverseDependencies { get; set; }
    public int[] DirectDependencies { get; set; }
    public int BundleFlags { get; set; }
    public long HashName { get; set; }
    public long HashVersion { get; set; }
    public RootCategory Category { get; set; }
}

public class AssetInfo
{
    public long PathHashHead { get; set; }
    public string Path { get; set; }
    public int BundleIndex { get; set; }
    public int AssetSize { get; set; }
}

public class MappingStr
{
    public long hash;
    public int offset;
}

public class ManifestScheme
{
    public string Version { get; set; }
    public string Hash { get; set; }
    public string PerforceCl { get; set; }
    public long AssetInfoAddress { get; set; }
    public long BundleAddress { get; set; }
    public long BundleArrayAddress { get; set; }
    public long DataAddress { get; set; }
    public List<Bundle> Bundles { get; set; } = [];
    public List<AssetInfo> Assets { get; set; } = [];
}