using BydTools.Utils;

namespace BydTools.VFS.PostProcessors;

/// <summary>
/// Decrypts SparkBuffer .bytes files to JSON.
/// </summary>
public sealed class SparkBufferPostProcessor(ILogger logger, string allowExtension = ".bytes") : IPostProcessor
{
    public bool TryProcess(byte[] data, string outputPath)
    {
        if (!Path.GetExtension(outputPath.AsSpan()).Equals(allowExtension, StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var jsonFilePath = Path.ChangeExtension(outputPath, ".json");
            var utf8Json = SparkBuffer.SparkBuffer.DecryptToUtf8Bytes(data);
            if (utf8Json.Length > 0)
            {
                File.WriteAllBytes(jsonFilePath, utf8Json);
                if (logger.IsVerboseEnabled)
                {
                    logger.Verbose(
                        $"  Decrypted SparkBuffer: {Path.GetFileName(outputPath)} -> {Path.GetFileName(jsonFilePath)}"
                    );
                }
                return true;
            }
        }
        catch (Exception ex)
        {
            if (logger.IsVerboseEnabled)
            {
                logger.Verbose(
                    $"  SparkBuffer decryption failed for {Path.GetFileName(outputPath)}: {ex.Message}"
                );
            }
        }

        return false;
    }

    public async ValueTask<bool> TryProcessAsync(
        byte[] data,
        string outputPath,
        CancellationToken cancellationToken = default
    )
    {
        if (!Path.GetExtension(outputPath.AsSpan()).Equals(allowExtension, StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var jsonFilePath = Path.ChangeExtension(outputPath, ".json");
            var utf8Json = SparkBuffer.SparkBuffer.DecryptToUtf8Bytes(data);
            if (utf8Json.Length > 0)
            {
                await File.WriteAllBytesAsync(jsonFilePath, utf8Json, cancellationToken).ConfigureAwait(false);
                if (logger.IsVerboseEnabled)
                {
                    logger.Verbose(
                        $"  Decrypted SparkBuffer: {Path.GetFileName(outputPath)} -> {Path.GetFileName(jsonFilePath)}"
                    );
                }
                return true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (logger.IsVerboseEnabled)
            {
                logger.Verbose(
                    $"  SparkBuffer decryption failed for {Path.GetFileName(outputPath)}: {ex.Message}"
                );
            }
        }

        return false;
    }
}
