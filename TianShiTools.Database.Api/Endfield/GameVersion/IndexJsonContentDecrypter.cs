using System.Text;
using System.Text.Json;

namespace TianShiTools.Database.Api.Endfield.GameVersion;

public static class IndexJsonContentDecrypter
{
    private const string LegacyMasterKey = "Assets/Beyond/DynamicAssets/";
    private const string IndexMasterKey = "Assets/Beyond/DynamicAssets/Gameplay/UI/Fonts/";

    private static readonly string[] MasterKeys =
    {
        IndexMasterKey,
        LegacyMasterKey
    };

    /// <summary>
    /// Decrypts encrypted index JSON bytes into first-stage plain bytes.
    /// </summary>
    private static byte[] DecryptFirstStage(byte[] encryptedJsonData)
    {
        if (encryptedJsonData is not { Length: > 0 })
            throw new ArgumentNullException(nameof(encryptedJsonData));

        var base64Text = Encoding.ASCII.GetString(encryptedJsonData).Trim();
        if (string.IsNullOrWhiteSpace(base64Text))
            throw new ArgumentException("Input json data is empty.", nameof(encryptedJsonData));

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(base64Text);
        }
        catch (FormatException)
        {
            decoded = encryptedJsonData;
        }

        foreach (var masterKey in MasterKeys)
        {
            var plain = Deobfuscate(decoded, masterKey);
            if (LooksLikeJson(plain))
                return plain;
        }

        return Deobfuscate(decoded, IndexMasterKey);
    }

    /// <summary>
    /// Attempts to decode first-stage bytes as strict UTF-8 JSON text.
    /// </summary>
    private static bool TryDecodeUtf8Json(byte[] firstStageBytes, out string jsonText)
    {
        jsonText = string.Empty;
        if (firstStageBytes is not { Length: > 0 })
            return false;

        var utf8 = new UTF8Encoding(false, true);
        try
        {
            jsonText = utf8.GetString(firstStageBytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static byte[] Deobfuscate(byte[] decoded, string masterKey)
    {
        var key = Encoding.UTF8.GetBytes(masterKey);
        var plain = new byte[decoded.Length];
        for (var i = 0; i < decoded.Length; i++)
            plain[i] = (byte)((decoded[i] - key[i % key.Length] + 256) % 256);

        return plain;
    }

    private static bool LooksLikeJson(byte[] bytes)
    {
        if (bytes.Length == 0)
            return false;

        var i = 0;
        while (i < bytes.Length && (bytes[i] == (byte)' ' || bytes[i] == (byte)'\t' || bytes[i] == (byte)'\r' || bytes[i] == (byte)'\n'))
            i++;

        if (i >= bytes.Length)
            return false;

        var first = bytes[i];
        return first is (byte)'{' or (byte)'[';
    }

    public static async ValueTask<VfsIndex> Parse(Stream stream, CancellationToken cancellationToken = default)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, cancellationToken);
        var data = ms.ToArray();

        return TryDecodeUtf8Json(DecryptFirstStage(data), out var text) 
            ? JsonSerializer.Deserialize<VfsIndex>(text) 
            : throw new Exception("Failed to parse index JSON");
    }
}