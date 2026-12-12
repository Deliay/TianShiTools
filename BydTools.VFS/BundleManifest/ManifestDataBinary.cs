using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

public static class ManifestDataBinary
{
    public const uint HEAD1 = 0xFF11FF11; //4279369489
    public const uint HEAD2 = 0XF1F2F3F4; //4059231220

    public static ManifestScheme InitBinary(byte[] Encdata) =>
        InitBinary(Encdata.AsSpan());

    public static ManifestScheme InitBinary(ReadOnlySpan<byte> encData)
    {
        var data = Utils.DecompressDataToMemory(encData);
        return ReadFromSpan(data);
    }

    public static ManifestScheme ReadFromVfsStream(Stream manifestStream)
    {
        using var brotli = new BrotliStream(manifestStream, CompressionMode.Decompress, leaveOpen: true);
        using var mem = new MemoryStream();
        brotli.CopyTo(mem);
        return ReadFromSpan(mem.GetBuffer().AsSpan(0, (int)mem.Length));
    }

    public static async ValueTask<ManifestScheme> ReadFromVfsStreamAsync(
        Stream manifestStream,
        CancellationToken cancellationToken = default
    )
    {
        if (manifestStream.CanSeek && manifestStream.Length > 0)
        {
            var remaining = manifestStream.Length - manifestStream.Position;
            if (remaining > 0 && remaining <= int.MaxValue)
            {
                var compressed = GC.AllocateUninitializedArray<byte>((int)remaining);
                await manifestStream.ReadExactlyAsync(compressed, cancellationToken).ConfigureAwait(false);
                return await ReadFromCompressedBytesAsync(compressed, cancellationToken).ConfigureAwait(false);
            }
        }

        await using var brotli = new BrotliStream(manifestStream, CompressionMode.Decompress, leaveOpen: true);
        using var mem = new MemoryStream();
        await brotli.CopyToAsync(mem, cancellationToken).ConfigureAwait(false);
        return ReadFromSpan(mem.GetBuffer().AsSpan(0, (int)mem.Length));
    }

    public static async ValueTask<ManifestScheme> ReadFromCompressedBytesAsync(
        byte[] compressedManifestBytes,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(compressedManifestBytes);

        using var compressedStream = new MemoryStream(compressedManifestBytes, writable: false);
        await using var brotli = new BrotliStream(compressedStream, CompressionMode.Decompress, leaveOpen: true);
        using var mem = new MemoryStream();
        await brotli.CopyToAsync(mem, cancellationToken).ConfigureAwait(false);
        return ReadFromSpan(mem.GetBuffer().AsSpan(0, (int)mem.Length));
    }

    public static ManifestScheme ReadFromStream(BinaryReader br)
    {
        if (br.BaseStream is MemoryStream ms && ms.TryGetBuffer(out var seg) && ms.Position == 0)
            return ReadFromSpan(seg.AsSpan());

        var scheme = new ManifestScheme();
        if (br.ReadUInt32() != HEAD1) throw new Exception("Invalid Manifest HEAD1");

        scheme.Version = Utils.ReadLenUnicodeString(br);

        if (br.ReadUInt32() != HEAD2) throw new Exception("Invalid Manifest HEAD2");

        scheme.Hash = Utils.ReadLenUnicodeString(br);
        scheme.PerforceCl = Utils.ReadLenUnicodeString(br);

        int assetInfoSize = br.ReadInt32();
        scheme.AssetInfoAddress = br.BaseStream.Position;
        br.BaseStream.Seek(assetInfoSize, SeekOrigin.Current);

        int bundleSize = br.ReadInt32();
        scheme.BundleAddress = br.BaseStream.Position;
        br.BaseStream.Seek(bundleSize, SeekOrigin.Current);

        int bundleArraySize = br.ReadInt32();
        scheme.BundleArrayAddress = br.BaseStream.Position;
        br.BaseStream.Seek(bundleArraySize, SeekOrigin.Current);

        scheme.DataAddress = br.BaseStream.Position + 4;

        br.BaseStream.Position = scheme.BundleArrayAddress;
        int bundleCount = br.ReadInt32();
        scheme.Bundles.EnsureCapacity(bundleCount);
        for (int i = 0; i < bundleCount; i++)
        {
            var b = new Bundle();

            b.BundleIndex = br.ReadInt32();
            int nameOffset = br.ReadInt32();
            int depsOffset = br.ReadInt32();
            int revDepsOffset = br.ReadInt32();
            int dirDepsOffset = br.ReadInt32();
            b.BundleFlags = br.ReadInt32();
            b.HashName = br.ReadInt64();
            b.HashVersion = br.ReadInt64();
            b.Category = (RootCategory)br.ReadInt32();
            br.ReadInt32(); //Skip 0x00 padding;
            long currPos = br.BaseStream.Position;

            b.Name = Utils.ReadStringAt(br, scheme.DataAddress, nameOffset);
            b.Dependencies = Utils.ReadIntArrayAt(br, scheme.DataAddress, depsOffset);
            b.DirectReverseDependencies = Utils.ReadIntArrayAt(br, scheme.DataAddress, revDepsOffset);
            b.DirectDependencies = Utils.ReadIntArrayAt(br, scheme.DataAddress, dirDepsOffset);
            scheme.Bundles.Add(b);
            br.BaseStream.Position = currPos;
        }

        br.BaseStream.Seek(scheme.AssetInfoAddress, SeekOrigin.Begin);
        int assetCapacity = br.ReadInt32();
        br.BaseStream.Seek(assetCapacity * 8, SeekOrigin.Current); //Skip Buckets
        int assetCount = (int)((scheme.AssetInfoAddress + assetInfoSize) - br.BaseStream.Position) / 24;
        scheme.Assets.EnsureCapacity(assetCount);
        for (int i = 0; i < assetCount; i++)
        {
            var info = new AssetInfo();
            info.PathHashHead = br.ReadInt64();
            int pathOffset = br.ReadInt32();
            info.BundleIndex = br.ReadInt32();
            info.AssetSize = br.ReadInt32();
            br.ReadInt32();

            info.Path = Utils.ReadCompressStringAt(br, scheme.DataAddress, pathOffset);
            scheme.Assets.Add(info);
        }

        return scheme;
    }

    public static ManifestScheme ReadFromSpan(ReadOnlySpan<byte> data)
    {
        int pos = 0;
        var scheme = new ManifestScheme();

        if (BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos, 4)) != HEAD1)
            throw new Exception("Invalid Manifest HEAD1");
        pos += 4;

        scheme.Version = ReadLenUnicodeString(data, ref pos);

        if (BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos, 4)) != HEAD2)
            throw new Exception("Invalid Manifest HEAD2");
        pos += 4;

        scheme.Hash = ReadLenUnicodeString(data, ref pos);
        scheme.PerforceCl = ReadLenUnicodeString(data, ref pos);

        int assetInfoSize = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
        pos += 4;
        scheme.AssetInfoAddress = pos;
        pos += assetInfoSize;

        int bundleSize = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
        pos += 4;
        scheme.BundleAddress = pos;
        pos += bundleSize;

        int bundleArraySize = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
        pos += 4;
        scheme.BundleArrayAddress = pos;
        pos += bundleArraySize;

        int dataAddress = pos + 4;
        scheme.DataAddress = dataAddress;

        pos = (int)scheme.BundleArrayAddress;
        int bundleCount = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
        pos += 4;
        scheme.Bundles = new List<Bundle>(bundleCount);

        for (int i = 0; i < bundleCount; i++)
        {
            int bundleIndex = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
            int nameOffset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 4, 4));
            int depsOffset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 8, 4));
            int revDepsOffset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 12, 4));
            int dirDepsOffset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 16, 4));
            int bundleFlags = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 20, 4));
            long hashName = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(pos + 24, 8));
            long hashVersion = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(pos + 32, 8));
            var category = (RootCategory)BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 40, 4));
            pos += 48; // includes 4B 0x00 padding

            scheme.Bundles.Add(new Bundle
            {
                BundleIndex = bundleIndex,
                Name = ReadStringAt(data, dataAddress + nameOffset),
                Dependencies = ReadIntArrayAt(data, dataAddress + depsOffset),
                DirectReverseDependencies = ReadIntArrayAt(data, dataAddress + revDepsOffset),
                DirectDependencies = ReadIntArrayAt(data, dataAddress + dirDepsOffset),
                BundleFlags = bundleFlags,
                HashName = hashName,
                HashVersion = hashVersion,
                Category = category,
            });
        }

        pos = (int)scheme.AssetInfoAddress;
        int assetCapacity = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
        pos += 4 + assetCapacity * 8; // Skip Buckets
        int assetCount = ((int)scheme.AssetInfoAddress + assetInfoSize - pos) / 24;
        scheme.Assets = new List<AssetInfo>(Math.Max(0, assetCount));

        Span<byte> stackDecompressBuf = stackalloc byte[1024];

        for (int i = 0; i < assetCount; i++)
        {
            long pathHashHead = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(pos, 8));
            int pathOffset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 8, 4));
            int bundleIndex = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 12, 4));
            int assetSize = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos + 16, 4));
            pos += 24;

            int strPos = dataAddress + pathOffset;
            int compressLen = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(strPos, 4));
            ReadOnlySpan<byte> compressed = data.Slice(strPos + 4, compressLen);

            scheme.Assets.Add(new AssetInfo
            {
                PathHashHead = pathHashHead,
                Path = Utils.DecompressUnicodeString(compressed, stackDecompressBuf),
                BundleIndex = bundleIndex,
                AssetSize = assetSize,
            });
        }

        return scheme;
    }

    private static string ReadLenUnicodeString(ReadOnlySpan<byte> data, ref int pos)
    {
        int len = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
        pos += 4;
        int byteLen = len * 2;
        string s = Encoding.Unicode.GetString(data.Slice(pos, byteLen));
        pos += byteLen;
        return s;
    }

    private static string ReadStringAt(ReadOnlySpan<byte> data, int offset)
    {
        int len = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));
        return Encoding.Unicode.GetString(data.Slice(offset + 4, len));
    }

    private static int[] ReadIntArrayAt(ReadOnlySpan<byte> data, int offset)
    {
        int count = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));
        if (count == 0)
            return [];

        int[] res = GC.AllocateUninitializedArray<int>(count);
        ReadOnlySpan<byte> slice = data.Slice(offset + 4, count * 4);
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.Cast<byte, int>(slice).CopyTo(res);
        }
        else
        {
            for (int i = 0; i < count; i++)
                res[i] = BinaryPrimitives.ReadInt32LittleEndian(slice.Slice(i * 4, 4));
        }
        return res;
    }
}
