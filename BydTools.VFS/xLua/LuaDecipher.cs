using System.Buffers;
using System.Buffers.Text;
using System.Text;
using BydTools.Utils.Crypto;

namespace BydTools.VFS.xLua;

/// <summary>
/// Provides functionality to decrypt encrypted Lua bytecode
/// </summary>
public static class LuaDecipher
{
    private static readonly string[] Keys =
    [
        "cynb5",
        "paeky",
        "xmF5og",
        "ud35+e",
        "72iUy",
        "azWk3",
        "901lU",
        "dDfl2",
    ];

    private const string InitialKey = "Assets/Beyond/InitialAssets/";
    private const string DefaultDecryptionKey = "Assets/Beyond/DynamicAssets/Gameplay/UI/Fonts/";

    private static readonly string? CachedMasterKey = ComputeMasterKey();
    private static readonly byte[]? CachedMasterKeyBytes =
        string.IsNullOrEmpty(CachedMasterKey) ? null : Encoding.UTF8.GetBytes(CachedMasterKey);

    public static byte[]? DecryptLua(string encryptedLuaBase64)
    {
        try
        {
            byte[]? keyBytes = CachedMasterKeyBytes;
            if (keyBytes is null)
                return null;

            byte[] data = Convert.FromBase64String(encryptedLuaBase64);
            return XXTEA.Decrypt(data, keyBytes);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static byte[]? DecryptLua(byte[] encryptedData)
    {
        try
        {
            byte[]? keyBytes = CachedMasterKeyBytes;
            if (keyBytes is null)
                return null;

            return XXTEA.Decrypt(encryptedData, keyBytes);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static byte[]? DecryptLuaWithKey(string encryptedLuaBase64, string customKey)
    {
        try
        {
            if (string.IsNullOrEmpty(customKey))
                return null;

            byte[] data = Convert.FromBase64String(encryptedLuaBase64);
            return XXTEA.Decrypt(data, Encoding.UTF8.GetBytes(customKey));
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static byte[]? DecryptLuaWithKey(byte[] encryptedData, string customKey)
    {
        try
        {
            if (string.IsNullOrEmpty(customKey))
                return null;

            return XXTEA.Decrypt(encryptedData, Encoding.UTF8.GetBytes(customKey));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the cached master key used for decryption.
    /// </summary>
    public static string? GetMasterKey() => CachedMasterKey;

    /// <summary>
    /// Gets the cached UTF-8 encoded master key bytes.
    /// </summary>
    public static ReadOnlySpan<byte> GetMasterKeyUtf8() => CachedMasterKeyBytes;

    private static string? ComputeMasterKey()
    {
        if (Keys.Length <= 5)
            return null;

        string encryptedMasterKey = $"{Keys[1]}{Keys[5]}{Keys[3]}{Keys[2]}==";
        byte[]? masterKeyBytes = DecryptSubtraction(encryptedMasterKey, InitialKey);
        if (masterKeyBytes == null || masterKeyBytes.Length == 0)
            return null;

        return Encoding.UTF8.GetString(masterKeyBytes);
    }

    public static byte[]? DecryptLuaWithMasterKey(string encryptedLuaBase64, string masterKey)
    {
        try
        {
            byte[] data = Convert.FromBase64String(encryptedLuaBase64);
            ReadOnlySpan<byte> keyBytes = ReferenceEquals(masterKey, CachedMasterKey) && CachedMasterKeyBytes is not null
                ? CachedMasterKeyBytes
                : Encoding.UTF8.GetBytes(masterKey);
            return XXTEA.Decrypt(data, keyBytes);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static byte[]? DecryptLuaWithMasterKey(byte[] encryptedData, string masterKey)
    {
        try
        {
            ReadOnlySpan<byte> keyBytes = ReferenceEquals(masterKey, CachedMasterKey) && CachedMasterKeyBytes is not null
                ? CachedMasterKeyBytes
                : Encoding.UTF8.GetBytes(masterKey);
            return XXTEA.Decrypt(encryptedData, keyBytes);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Decodes UTF-8 Base64 Lua bytes directly without intermediate string allocation and decrypts with pre-encoded key bytes.
    /// </summary>
    public static byte[]? DecryptLuaBase64Utf8(ReadOnlySpan<byte> utf8Base64, ReadOnlySpan<byte> masterKeyBytes)
    {
        if (utf8Base64.IsEmpty || masterKeyBytes.IsEmpty)
            return null;

        int start = 0;
        while (start < utf8Base64.Length && utf8Base64[start] <= (byte)' ')
            start++;
        int end = utf8Base64.Length - 1;
        while (end >= start && utf8Base64[end] <= (byte)' ')
            end--;

        ReadOnlySpan<byte> trimmed = utf8Base64.Slice(start, end - start + 1);
        if (trimmed.IsEmpty)
            return null;

        int maxLen = Base64.GetMaxDecodedFromUtf8Length(trimmed.Length);
        byte[] rented = ArrayPool<byte>.Shared.Rent(maxLen);
        try
        {
            if (Base64.DecodeFromUtf8(trimmed, rented, out _, out int written) != OperationStatus.Done)
                return null;

            return XXTEA.Decrypt(rented.AsSpan(0, written), masterKeyBytes);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static byte[]? DecryptSubtraction(string encryptedText, string? key = null)
    {
        try
        {
            if (string.IsNullOrEmpty(key))
                key = DefaultDecryptionKey;

            byte[] data = Convert.FromBase64String(encryptedText);
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            int keyLen = keyBytes.Length;

            if (keyLen == 0)
                return data;

            for (int i = 0; i < data.Length; i++)
                data[i] = unchecked((byte)(data[i] - keyBytes[i % keyLen]));

            return data;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static bool TryDecryptLua(string encryptedLuaBase64, out byte[]? decryptedData)
    {
        decryptedData = DecryptLua(encryptedLuaBase64);
        return decryptedData != null && decryptedData.Length > 0;
    }

    public static bool TryDecryptLua(byte[] encryptedData, out byte[]? decryptedData)
    {
        decryptedData = DecryptLua(encryptedData);
        return decryptedData != null && decryptedData.Length > 0;
    }

    public static bool IsValidLuaBytecode(byte[]? data) =>
        data is not null && IsValidLuaBytecode(data.AsSpan());

    public static bool IsValidLuaBytecode(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
            return false;

        // Check for Lua bytecode signature (0x1B 'L' 'u' 'a')
        if (data[0] == 0x1B && data[1] == 0x4C && data[2] == 0x75 && data[3] == 0x61)
            return true;

        try
        {
            int prefixLen = Math.Min(1000, data.Length);
            ReadOnlySpan<char> text = Encoding.UTF8.GetString(data[..prefixLen]).AsSpan();
            text = text.TrimStart("\uFEFF\r\n \t");

            if (
                text.StartsWith("local ")
                || text.StartsWith("function ")
                || text.StartsWith("return ")
                || text.StartsWith("require ")
                || text.StartsWith("--")
                || text.StartsWith("config ")
                || text.Contains("local ", StringComparison.Ordinal)
                || text.Contains("function(", StringComparison.Ordinal)
            )
            {
                return true;
            }

            if (data.Length > 10)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    byte b = data[i];
                    if (b >= 128 && b < 0xC0)
                        return false;
                }
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }
}
