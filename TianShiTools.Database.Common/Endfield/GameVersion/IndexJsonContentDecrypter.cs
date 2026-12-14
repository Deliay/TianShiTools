using System.Buffers;
using System.Buffers.Text;
using System.Text.Json;

namespace TianShiTools.Database.Common.Endfield.GameVersion;

public static class IndexJsonContentDecrypter
{
    private static ReadOnlySpan<byte> IndexMasterKeyUtf8 => "Assets/Beyond/DynamicAssets/Gameplay/UI/Fonts/"u8;
    private static ReadOnlySpan<byte> LegacyMasterKeyUtf8 => "Assets/Beyond/DynamicAssets/"u8;

    private static ReadOnlySpan<byte> TrimAsciiWhitespace(ReadOnlySpan<byte> span)
    {
        var start = 0;
        while (start < span.Length && span[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            start++;

        var end = span.Length;
        while (end > start && span[end - 1] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            end--;

        return span[start..end];
    }

    private static void Deobfuscate(ReadOnlySpan<byte> decoded, Span<byte> destination, ReadOnlySpan<byte> key)
    {
        var keyLen = key.Length;
        for (var i = 0; i < decoded.Length; i++)
        {
            destination[i] = unchecked((byte)(decoded[i] - key[i % keyLen]));
        }
    }

    private static bool LooksLikeJson(ReadOnlySpan<byte> bytes)
    {
        var i = 0;
        while (i < bytes.Length && bytes[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            i++;

        return i < bytes.Length && bytes[i] is (byte)'{' or (byte)'[';
    }

    public static async ValueTask<VfsIndex> Parse(Stream stream, CancellationToken cancellationToken = default)
    {
        byte[]? rentedInput = null;
        byte[]? rentedPlain = null;
        try
        {
            int length;
            if (stream.CanSeek && stream.Length > 0)
            {
                length = (int)(stream.Length - stream.Position);
                rentedInput = ArrayPool<byte>.Shared.Rent(length);
                await stream.ReadExactlyAsync(rentedInput.AsMemory(0, length), cancellationToken);
            }
            else
            {
                using var ms = new MemoryStream();
                await stream.CopyToAsync(ms, cancellationToken);
                length = (int)ms.Length;
                rentedInput = ArrayPool<byte>.Shared.Rent(length);
                ms.GetBuffer().AsSpan(0, length).CopyTo(rentedInput);
            }

            if (length == 0)
                throw new ArgumentException("Input json data is empty.", nameof(stream));

            var trimmed = TrimAsciiWhitespace(rentedInput.AsSpan(0, length));
            if (trimmed.IsEmpty)
                throw new ArgumentException("Input json data is empty.", nameof(stream));

            // Attempt Base64 decode into rentedPlain (which is also used as scratch)
            rentedPlain = ArrayPool<byte>.Shared.Rent(Math.Max(length, Base64.GetMaxDecodedFromUtf8Length(trimmed.Length)));

            ReadOnlySpan<byte> decoded;
            Span<byte> output;
            if (Base64.DecodeFromUtf8(trimmed, rentedPlain, out _, out var bytesWritten) == OperationStatus.Done)
            {
                // Decoded bytes are in rentedPlain[..bytesWritten]; reuse rentedInput as output buffer
                decoded = rentedPlain.AsSpan(0, bytesWritten);
                output = rentedInput.AsSpan(0, bytesWritten);
            }
            else
            {
                // Raw bytes were not Base64
                decoded = rentedInput.AsSpan(0, length);
                output = rentedPlain.AsSpan(0, length);
            }

            Deobfuscate(decoded, output, IndexMasterKeyUtf8);
            if (!LooksLikeJson(output))
            {
                Deobfuscate(decoded, output, LegacyMasterKeyUtf8);
                if (!LooksLikeJson(output))
                {
                    Deobfuscate(decoded, output, IndexMasterKeyUtf8);
                }
            }

            return JsonSerializer.Deserialize<VfsIndex>(output);
        }
        finally
        {
            if (rentedInput is not null) ArrayPool<byte>.Shared.Return(rentedInput);
            if (rentedPlain is not null) ArrayPool<byte>.Shared.Return(rentedPlain);
        }
    }
}
