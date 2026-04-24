using System.IO.Compression;

public static class ManifestDataBinary
{
    public const uint HEAD1 = 0xFF11FF11; //4279369489
    public const uint HEAD2 = 0XF1F2F3F4; //4059231220

    public static ManifestScheme InitBinary(byte[] Encdata)
    {
        var data = Utils.DecompressDataToMemory(Encdata);
        using (var ms = new MemoryStream(data))
        using (var br = new BinaryReader(ms))
        {
            return ReadFromStream(br);
        }
    }

    public static ManifestScheme ReadFromVfsStream(Stream manifestStream)
    {
        using var brotli = new BrotliStream(manifestStream, CompressionMode.Decompress);
        using var mem = new MemoryStream();
        brotli.CopyTo(mem);
        mem.Seek(0, SeekOrigin.Begin);
        using var br = new BinaryReader(mem);

        return ReadFromStream(br);
    }

    public static ManifestScheme ReadFromStream(BinaryReader br)
    {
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
}