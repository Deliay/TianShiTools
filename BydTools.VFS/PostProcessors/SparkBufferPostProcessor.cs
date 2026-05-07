using BydTools.Utils;
using BydTools.VFS.SparkBuffer;

namespace BydTools.VFS.PostProcessors;

/// <summary>
/// Decrypts SparkBuffer .bytes files to JSON.
/// </summary>
public sealed class SparkBufferPostProcessor(ILogger logger, string allowExtension = ".bytes") : IPostProcessor
{
    public bool TryProcess(byte[] data, string outputPath)
    {
        if (!Path.GetExtension(outputPath).Equals(allowExtension, StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var decryptedJson = SparkBuffer.SparkBuffer.Decrypt(data);
            if (!string.IsNullOrEmpty(decryptedJson))
            {
                var jsonFilePath = Path.ChangeExtension(outputPath, ".json");
                File.WriteAllText(jsonFilePath, decryptedJson);
                logger.Verbose(
                    $"  Decrypted SparkBuffer: {Path.GetFileName(outputPath)} -> {Path.GetFileName(jsonFilePath)}"
                );
                return true;
            }
        }
        catch (Exception ex)
        {
            logger.Verbose(
                $"  SparkBuffer decryption failed for {Path.GetFileName(outputPath)}: {ex.Message}"
            );
        }

        return false;
    }
}
