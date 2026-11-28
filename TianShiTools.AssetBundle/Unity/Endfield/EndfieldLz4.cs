using System.Runtime.CompilerServices;

namespace TianShiTools.AssetBundle.Unity.Endfield;

/// <summary>
/// Bounds-checked Endfield LZ4Inv block decoder.
/// Ported from AKEDatabase's endfield_lz4.py.
/// </summary>
public static class EndfieldLz4
{
    public const int MaxOutputSize = 512 * 1024 * 1024;

    public static byte[] Decompress(ReadOnlySpan<byte> data, int uncompressedSize)
    {
        if (uncompressedSize < 0 || uncompressedSize > MaxOutputSize)
            throw new InvalidDataException($"Endfield LZ4 block exceeds output limit: {uncompressedSize}");

        var output = new byte[uncompressedSize];
        Decompress(data, output);
        return output;
    }

    public static void Decompress(ReadOnlySpan<byte> data, Span<byte> output)
    {
        var uncompressedSize = output.Length;
        if (uncompressedSize > MaxOutputSize)
            throw new InvalidDataException($"Endfield LZ4 block exceeds output limit: {uncompressedSize}");

        var pos = 0;
        var outPos = 0;
        var dataSize = data.Length;

        while (pos < dataSize && outPos < uncompressedSize)
        {
            var token = data[pos++];
            var literal = ReadLength(data, ref pos, (token & 3) | ((token >> 2) & 12));
            if (pos + literal > dataSize || outPos + literal > uncompressedSize)
                throw new InvalidDataException("Invalid Endfield LZ4 literal range");

            data.Slice(pos, literal).CopyTo(output.Slice(outPos, literal));
            pos += literal;
            outPos += literal;

            if (pos == dataSize || outPos == uncompressedSize)
                break;

            if (pos + 2 > dataSize)
                throw new InvalidDataException("Truncated Endfield LZ4 offset");

            var back = (data[pos] << 8) | data[pos + 1];
            pos += 2;

            var match = ReadLength(data, ref pos, ((token >> 2) & 3) | ((token >> 4) & 12)) + 4;
            if (back == 0 || back > outPos || outPos + match > uncompressedSize)
                throw new InvalidDataException("Invalid Endfield LZ4 back reference");

            var start = outPos - back;
            if (match <= back)
            {
                output.Slice(start, match).CopyTo(output.Slice(outPos, match));
            }
            else if (back == 1)
            {
                output.Slice(outPos, match).Fill(output[start]);
            }
            else
            {
                // Doubling overlap copy: O(log(match / back)) Span copies
                output.Slice(start, back).CopyTo(output.Slice(outPos, back));
                var copied = back;
                while (copied < match)
                {
                    var chunk = Math.Min(copied, match - copied);
                    output.Slice(outPos, chunk).CopyTo(output.Slice(outPos + copied, chunk));
                    copied += chunk;
                }
            }

            outPos += match;
        }

        if (outPos != uncompressedSize || pos != dataSize)
            throw new InvalidDataException($"Endfield LZ4 size mismatch: decoded {outPos}/{uncompressedSize}, consumed {pos}/{dataSize}");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadLength(ReadOnlySpan<byte> data, ref int pos, int value)
    {
        if (value == 15)
        {
            while (true)
            {
                if (pos >= data.Length)
                    throw new InvalidDataException("Truncated Endfield LZ4 length");
                var n = data[pos++];
                value += n;
                if (n != 255)
                    break;
            }
        }

        return value;
    }
}
