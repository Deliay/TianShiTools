using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using BydTools.VFS.BundleManifest;

namespace BydTools.VFS.PostProcessors;

public class BundleManifestProcessor : IPostProcessor
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = BundleManifestSchema.Default,
    };
    
    public bool TryProcess(byte[] data, string outputPath)
    {
        var raw = ManifestDataBinary.InitBinary(data);
        var json = JsonSerializer.SerializeToUtf8Bytes(raw, Options);
        
        
        File.WriteAllBytes(Path.ChangeExtension(outputPath, ".json"), json);

        return true;
    }
}
