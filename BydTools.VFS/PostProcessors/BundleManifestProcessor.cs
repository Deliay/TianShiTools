using System.Text.Encodings.Web;
using System.Text.Json;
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
        using var fs = File.Create(Path.ChangeExtension(outputPath, ".json"));
        JsonSerializer.Serialize(fs, raw, Options);
        return true;
    }

    public async ValueTask<bool> TryProcessAsync(
        byte[] data,
        string outputPath,
        CancellationToken cancellationToken = default
    )
    {
        var raw = ManifestDataBinary.InitBinary(data);
        await using var fs = new FileStream(
            Path.ChangeExtension(outputPath, ".json"),
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 64 * 1024,
            FileOptions.Asynchronous
        );
        await JsonSerializer.SerializeAsync(fs, raw, Options, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
