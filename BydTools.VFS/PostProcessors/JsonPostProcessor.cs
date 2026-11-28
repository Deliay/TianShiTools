using BydTools.Utils;
using BydTools.Utils.Crypto;
using BydTools.VFS;
using BydTools.VFS.Json;
using BydTools.VFS.PostProcessors;
using BydTools.VFS.xLua;

public sealed class JsonPostProcessor(ILogger logger) : IPostProcessor, IPostProcessorWithVFSInfo
{
    private readonly SparkBufferPostProcessor spark = new(logger, ".json");

    public bool TryProcess(byte[] data, string outputPath)
    {
        throw new NotImplementedException();
    }

    public bool TryProcess(VFBlockMainInfo block, FVFBlockChunkInfo chunk, FVFBlockFileInfo vfFile, byte[] data, string outputPath)
    {
        if (!vfFile.bUseEncrypt)
        {
            File.WriteAllBytes(outputPath, data);
            logger.Info(outputPath);
            return true;
        }
        try
        {
            var raw = JsonContentDecrypter.DecryptFirstStage(data);
            if (JsonContentDecrypter.TryDecodeUtf8Json(raw, out var text))
            {
                File.WriteAllText(outputPath, text);
                logger.Info(outputPath);
                return true;
            }

            if (spark.TryProcess(data, outputPath))
            {
                logger.Info(outputPath);
                return true;
            }

            var keyBytes = LuaDecipher.GetMasterKeyUtf8();
            var teaResult = keyBytes.IsEmpty ? null : XXTEA.Decrypt(data, keyBytes);

            if (teaResult is { Length: > 0 })
            {
                File.WriteAllBytes(outputPath, teaResult);
                logger.Info(outputPath);
                return true;
            }

            File.WriteAllBytes(outputPath, data);
            return false;
        }
        catch (Exception e)
        {
            logger.Error($"File {outputPath} decrypt with DecryptFirstStage failed: {e.Message}");
            return false;
        }
    }

    public async ValueTask<bool> TryProcessAsync(
        VFBlockMainInfo block,
        FVFBlockChunkInfo chunk,
        FVFBlockFileInfo vfFile,
        byte[] data,
        string outputPath,
        CancellationToken cancellationToken = default
    )
    {
        if (!vfFile.bUseEncrypt)
        {
            await File.WriteAllBytesAsync(outputPath, data, cancellationToken).ConfigureAwait(false);
            logger.Info(outputPath);
            return true;
        }
        try
        {
            var raw = JsonContentDecrypter.DecryptFirstStage(data);
            if (JsonContentDecrypter.TryDecodeUtf8Json(raw, out var text))
            {
                await File.WriteAllTextAsync(outputPath, text, cancellationToken).ConfigureAwait(false);
                logger.Info(outputPath);
                return true;
            }

            if (await spark.TryProcessAsync(data, outputPath, cancellationToken).ConfigureAwait(false))
            {
                logger.Info(outputPath);
                return true;
            }

            var keyBytes = LuaDecipher.GetMasterKeyUtf8();
            var teaResult = keyBytes.IsEmpty ? null : XXTEA.Decrypt(data, keyBytes);

            if (teaResult is { Length: > 0 })
            {
                await File.WriteAllBytesAsync(outputPath, teaResult, cancellationToken).ConfigureAwait(false);
                logger.Info(outputPath);
                return true;
            }

            await File.WriteAllBytesAsync(outputPath, data, cancellationToken).ConfigureAwait(false);
            return false;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.Error($"File {outputPath} decrypt with DecryptFirstStage failed: {e.Message}");
            return false;
        }
    }
}
