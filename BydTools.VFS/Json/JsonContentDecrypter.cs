using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace BydTools.VFS.Json;

public class JsonContentDecrypter
{
    private static ReadOnlySpan<byte> IndexMasterKeyUtf8 => "Assets/Beyond/DynamicAssets/Gameplay/UI/Fonts/"u8;
    private static ReadOnlySpan<byte> LegacyMasterKeyUtf8 => "Assets/Beyond/DynamicAssets/"u8;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Decrypts encrypted index JSON bytes into first-stage plain bytes.
    /// </summary>
    public static byte[] DecryptFirstStage(byte[] encryptedJsonData)
    {
        if (encryptedJsonData is not { Length: > 0 })
            throw new ArgumentNullException(nameof(encryptedJsonData));

        return DecryptFirstStage(encryptedJsonData.AsSpan());
    }

    /// <summary>
    /// Decrypts encrypted index JSON bytes into first-stage plain bytes.
    /// </summary>
    public static byte[] DecryptFirstStage(ReadOnlySpan<byte> encryptedJsonData)
    {
        if (encryptedJsonData.IsEmpty)
            throw new ArgumentException("Input json data is empty.", nameof(encryptedJsonData));

        ReadOnlySpan<byte> trimmed = TrimAsciiWhitespace(encryptedJsonData);
        if (trimmed.IsEmpty)
            throw new ArgumentException("Input json data is empty.", nameof(encryptedJsonData));

        byte[]? rentedDecoded = null;
        ReadOnlySpan<byte> decoded = encryptedJsonData;

        int maxDecodedLen = Base64.GetMaxDecodedFromUtf8Length(trimmed.Length);
        if (maxDecodedLen > 0)
        {
            rentedDecoded = ArrayPool<byte>.Shared.Rent(maxDecodedLen);
            if (
                Base64.DecodeFromUtf8(trimmed, rentedDecoded, out _, out int bytesWritten)
                == OperationStatus.Done
            )
            {
                decoded = rentedDecoded.AsSpan(0, bytesWritten);
            }
            else
            {
                ArrayPool<byte>.Shared.Return(rentedDecoded);
                rentedDecoded = null;
            }
        }

        try
        {
            byte[] plain = GC.AllocateUninitializedArray<byte>(decoded.Length);

            Deobfuscate(decoded, IndexMasterKeyUtf8, plain);
            if (LooksLikeJson(plain))
                return plain;

            Deobfuscate(decoded, LegacyMasterKeyUtf8, plain);
            if (LooksLikeJson(plain))
                return plain;

            Deobfuscate(decoded, IndexMasterKeyUtf8, plain);
            return plain;
        }
        finally
        {
            if (rentedDecoded is not null)
                ArrayPool<byte>.Shared.Return(rentedDecoded);
        }
    }

    /// <summary>
    /// Attempts to decode first-stage bytes as strict UTF-8 JSON text.
    /// </summary>
    public static bool TryDecodeUtf8Json(byte[] firstStageBytes, out string jsonText)
    {
        if (firstStageBytes is not { Length: > 0 })
        {
            jsonText = string.Empty;
            return false;
        }
        return TryDecodeUtf8Json(firstStageBytes.AsSpan(), out jsonText);
    }

    /// <summary>
    /// Attempts to decode first-stage bytes as strict UTF-8 JSON text.
    /// </summary>
    public static bool TryDecodeUtf8Json(ReadOnlySpan<byte> firstStageBytes, out string jsonText)
    {
        jsonText = string.Empty;
        if (firstStageBytes.IsEmpty)
            return false;

        try
        {
            jsonText = StrictUtf8.GetString(firstStageBytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static ReadOnlySpan<byte> TrimAsciiWhitespace(ReadOnlySpan<byte> span)
    {
        int start = 0;
        while (start < span.Length && IsAsciiWhitespace(span[start]))
            start++;

        int end = span.Length - 1;
        while (end >= start && IsAsciiWhitespace(span[end]))
            end--;

        return span.Slice(start, end - start + 1);
    }

    private static bool IsAsciiWhitespace(byte b) =>
        b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

    private static void Deobfuscate(ReadOnlySpan<byte> decoded, ReadOnlySpan<byte> key, Span<byte> plain)
    {
        int keyLen = key.Length;
        for (int i = 0; i < decoded.Length; i++)
            plain[i] = unchecked((byte)(decoded[i] - key[i % keyLen]));
    }

    private static bool LooksLikeJson(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return false;

        int i = 0;
        while (i < bytes.Length && IsAsciiWhitespace(bytes[i]))
            i++;

        if (i >= bytes.Length)
            return false;

        byte first = bytes[i];
        return first is (byte)'{' or (byte)'[';
    }
}
