using System.Text;
using BydTools.Utils;
using BydTools.VFS.xLua;

namespace BydTools.VFS.PostProcessors;

/// <summary>
/// Decrypts encrypted Lua bytecode files.
/// </summary>
public sealed class LuaPostProcessor : IPostProcessor
{
    private readonly ILogger _logger;
    private readonly byte[] _masterKeyBytes;

    private LuaPostProcessor(ILogger logger, byte[] masterKeyBytes)
    {
        _logger = logger;
        _masterKeyBytes = masterKeyBytes;
    }

    /// <summary>
    /// Creates a <see cref="LuaPostProcessor"/> if the Lua master key can be derived.
    /// Returns <c>null</c> when the key is unavailable.
    /// </summary>
    public static LuaPostProcessor? TryCreate(ILogger logger)
    {
        var masterKeyBytes = LuaDecipher.GetMasterKeyUtf8();
        if (masterKeyBytes.IsEmpty)
            return null;

        logger.Verbose("Lua master key initialized successfully");
        return new LuaPostProcessor(logger, masterKeyBytes.ToArray());
    }

    public bool TryProcess(byte[] data, string outputPath)
    {
        try
        {
            var decryptedLua = LuaDecipher.DecryptLuaBase64Utf8(data, _masterKeyBytes);

            if (decryptedLua != null && LuaDecipher.IsValidLuaBytecode(decryptedLua))
            {
                var luaFilePath = Path.ChangeExtension(outputPath, ".lua");
                File.WriteAllBytes(luaFilePath, decryptedLua);
                if (_logger.IsVerboseEnabled)
                {
                    _logger.Verbose(
                        $"  Decrypted Lua: {Path.GetFileName(outputPath)} -> {Path.GetFileName(luaFilePath)}"
                    );
                }
                return true;
            }
        }
        catch (Exception ex)
        {
            if (_logger.IsVerboseEnabled)
            {
                _logger.Verbose(
                    $"  Lua decryption failed for {Path.GetFileName(outputPath)}: {ex.Message}"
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
        try
        {
            var decryptedLua = LuaDecipher.DecryptLuaBase64Utf8(data, _masterKeyBytes);

            if (decryptedLua != null && LuaDecipher.IsValidLuaBytecode(decryptedLua))
            {
                var luaFilePath = Path.ChangeExtension(outputPath, ".lua");
                await File.WriteAllBytesAsync(luaFilePath, decryptedLua, cancellationToken).ConfigureAwait(false);
                if (_logger.IsVerboseEnabled)
                {
                    _logger.Verbose(
                        $"  Decrypted Lua: {Path.GetFileName(outputPath)} -> {Path.GetFileName(luaFilePath)}"
                    );
                }
                return true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (_logger.IsVerboseEnabled)
            {
                _logger.Verbose(
                    $"  Lua decryption failed for {Path.GetFileName(outputPath)}: {ex.Message}"
                );
            }
        }

        return false;
    }
}
