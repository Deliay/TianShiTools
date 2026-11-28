using System.Buffers;
using System.IO.Compression;
using System.Text;

public static class Utils
{
    public static string ReadLenUnicodeString(BinaryReader br)
    {
        int len = br.ReadInt32();
        int byteLen = len * 2;
        if (byteLen == 0)
            return string.Empty;

        byte[] rented = ArrayPool<byte>.Shared.Rent(byteLen);
        try
        {
            br.BaseStream.ReadExactly(rented, 0, byteLen);
            return Encoding.Unicode.GetString(rented, 0, byteLen);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public static int[] ReadIntArrayAt(BinaryReader br, long dataPos, int offset)
    {
        long sPos = br.BaseStream.Position;
        br.BaseStream.Position = dataPos + offset;
        int count = br.ReadInt32();
        int[] res = count == 0 ? [] : new int[count];
        for (int i = 0; i < count; i++)
            res[i] = br.ReadInt32();
        br.BaseStream.Position = sPos;
        return res;
    }

    public static string ReadStringAt(BinaryReader br, long dataPos, int offset)
    {
        long sPos = br.BaseStream.Position;
        br.BaseStream.Position = dataPos + offset;

        int len = br.ReadInt32();
        string res;
        if (len == 0)
        {
            res = string.Empty;
        }
        else
        {
            byte[] rented = ArrayPool<byte>.Shared.Rent(len);
            try
            {
                br.BaseStream.ReadExactly(rented, 0, len);
                res = Encoding.Unicode.GetString(rented, 0, len);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
        br.BaseStream.Position = sPos;
        return res;
    }

    public static string ReadCompressStringAt(BinaryReader br, long dataPos, int offset)
    {
        long sPos = br.BaseStream.Position;
        br.BaseStream.Position = dataPos + offset;
        int compressLen = br.ReadInt32();
        byte[] rentedIn = ArrayPool<byte>.Shared.Rent(compressLen);
        try
        {
            br.BaseStream.ReadExactly(rentedIn, 0, compressLen);
            br.BaseStream.Position = sPos;
            Span<byte> stackBuf = stackalloc byte[1024];
            return DecompressUnicodeString(rentedIn.AsSpan(0, compressLen), stackBuf);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rentedIn);
        }
    }

    internal static string DecompressUnicodeString(
        ReadOnlySpan<byte> compressed,
        Span<byte> scratch
    )
    {
        if (BrotliDecoder.TryDecompress(compressed, scratch, out int written))
            return Encoding.Unicode.GetString(scratch[..written]);

        int size = Math.Max(4096, compressed.Length * 4);
        while (size <= 1024 * 1024)
        {
            byte[] rented = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                if (BrotliDecoder.TryDecompress(compressed, rented, out written))
                    return Encoding.Unicode.GetString(rented, 0, written);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
            size *= 4;
        }

        byte[] fallback = DecompressDataToMemory(compressed);
        return Encoding.Unicode.GetString(fallback);
    }

    public static byte[] DecompressDataToMemory(byte[] CompressData) =>
        DecompressDataToMemory(CompressData.AsSpan());

    public static byte[] DecompressDataToMemory(ReadOnlySpan<byte> compressData)
    {
        using var decoder = new BrotliDecoder();
        var output = new ArrayBufferWriter<byte>(Math.Max(256, compressData.Length * 2));
        ReadOnlySpan<byte> source = compressData;

        while (true)
        {
            Span<byte> dest = output.GetSpan(Math.Max(4096, source.Length * 2));
            OperationStatus status = decoder.Decompress(
                source,
                dest,
                out int bytesConsumed,
                out int bytesWritten
            );
            output.Advance(bytesWritten);
            source = source[bytesConsumed..];

            if (status == OperationStatus.Done)
                return output.WrittenSpan.ToArray();

            if (status == OperationStatus.DestinationTooSmall)
                continue;

            throw new InvalidDataException($"Brotli decompression failed with status: {status}");
        }
    }
}
