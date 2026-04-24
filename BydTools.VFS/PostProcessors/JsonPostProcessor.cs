
using System.IO.Compression;
using System.Reflection.Metadata.Ecma335;
using System.Text;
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
            
            var teaResult = XXTEA.Decrypt(data, Encoding.UTF8.GetBytes(LuaDecipher.GetMasterKey()));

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
}
