using System.Text.Json.Serialization;

namespace BydTools.VFS.BundleManifest;

[JsonSerializable(typeof(RootCategory))]
[JsonSerializable(typeof(Bundle))]
[JsonSerializable(typeof(AssetInfo))]
[JsonSerializable(typeof(MappingStr))]
[JsonSerializable(typeof(ManifestScheme))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
public partial class BundleManifestSchema : JsonSerializerContext
{
    
}