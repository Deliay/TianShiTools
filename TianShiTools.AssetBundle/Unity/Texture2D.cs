using System.Buffers;

namespace TianShiTools.AssetBundle.Unity;

public readonly record struct StreamingInfo(ulong Offset, uint Size, string Path);

public sealed class Texture2D
{
    public string Name { get; private set; } = string.Empty;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int CompleteImageSize { get; private set; }
    public TextureFormat TextureFormat { get; private set; }
    public int MipCount { get; private set; }
    public int ImageCount { get; private set; }
    public int TextureDimension { get; private set; }
    public byte[]? PlatformBlob { get; private set; }
    public byte[] ImageData { get; private set; } = [];
    public StreamingInfo StreamData { get; private set; }

    public UnityVersion UnityVersion { get; }
    public int TargetPlatform { get; }
    public long PathId { get; }

    public Texture2D(SerializedFile serializedFile, SerializedObjectInfo objectInfo)
    {
        UnityVersion = serializedFile.Version;
        TargetPlatform = serializedFile.TargetPlatform;
        PathId = objectInfo.PathId;

        var reader = serializedFile.Reader;
        reader.Position = objectInfo.ByteStart;

        if (serializedFile.EnableTypeTree && objectInfo.SerializedType?.RootNode is { } rootNode)
        {
            ReadFromTypeTree(reader, rootNode);
        }
        else
        {
            ReadBinary(reader, serializedFile.Version);
        }
    }

    internal static string? PeekName(SerializedFile serializedFile, SerializedObjectInfo objectInfo)
    {
        var reader = serializedFile.Reader;
        reader.Position = objectInfo.ByteStart;

        if (serializedFile.EnableTypeTree && objectInfo.SerializedType?.RootNode is { } rootNode)
        {
            foreach (var child in rootNode.Children)
            {
                if (child.Name == "m_Name")
                {
                    return ReadStringNode(reader, child);
                }

                SkipTypeTreeValue(reader, child);
            }

            return null;
        }

        return reader.ReadAlignedString();
    }

    public byte[] GetImageData(UnityBundle bundle)
    {
        if (ImageData.Length > 0)
            return ImageData;

        if (string.IsNullOrEmpty(StreamData.Path) || StreamData.Size == 0)
            return [];

        using var stream = bundle.OpenResourceStream(StreamData.Path)
            ?? throw new FileNotFoundException($"Resource stream not found: {StreamData.Path}", Path.GetFileName(StreamData.Path));

        stream.Position = (long)StreamData.Offset;
        var buffer = new byte[StreamData.Size];
        stream.ReadExactly(buffer);
        return buffer;
    }

    public async Task<byte[]> GetImageDataAsync(UnityBundle bundle, CancellationToken cancellationToken = default)
    {
        if (ImageData.Length > 0)
            return ImageData;

        if (string.IsNullOrEmpty(StreamData.Path) || StreamData.Size == 0)
            return [];

        await using var stream = bundle.OpenResourceStream(StreamData.Path)
            ?? throw new FileNotFoundException($"Resource stream not found: {StreamData.Path}", Path.GetFileName(StreamData.Path));

        stream.Position = (long)StreamData.Offset;
        var buffer = new byte[StreamData.Size];
        await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        return buffer;
    }

    internal readonly struct PooledImageData(byte[]? rented, byte[] data, int length) : IDisposable
    {
        public ReadOnlySpan<byte> Span => data.AsSpan(0, length);
        public byte[] RawArray => data;
        public int Length => length;

        public void Dispose()
        {
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented);
        }
    }

    internal PooledImageData GetImageDataPooled(UnityBundle bundle)
    {
        if (ImageData.Length > 0)
            return new PooledImageData(null, ImageData, ImageData.Length);

        if (string.IsNullOrEmpty(StreamData.Path) || StreamData.Size == 0)
            return new PooledImageData(null, [], 0);

        using var stream = bundle.OpenResourceStream(StreamData.Path)
            ?? throw new FileNotFoundException($"Resource stream not found: {StreamData.Path}", Path.GetFileName(StreamData.Path));

        stream.Position = (long)StreamData.Offset;
        var size = (int)StreamData.Size;
        var rented = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            stream.ReadExactly(rented.AsSpan(0, size));
            return new PooledImageData(rented, rented, size);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(rented);
            throw;
        }
    }

    internal async Task<PooledImageData> GetImageDataPooledAsync(UnityBundle bundle, CancellationToken cancellationToken = default)
    {
        if (ImageData.Length > 0)
            return new PooledImageData(null, ImageData, ImageData.Length);

        if (string.IsNullOrEmpty(StreamData.Path) || StreamData.Size == 0)
            return new PooledImageData(null, [], 0);

        await using var stream = bundle.OpenResourceStream(StreamData.Path)
            ?? throw new FileNotFoundException($"Resource stream not found: {StreamData.Path}", Path.GetFileName(StreamData.Path));

        stream.Position = (long)StreamData.Offset;
        var size = (int)StreamData.Size;
        var rented = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            await stream.ReadExactlyAsync(rented.AsMemory(0, size), cancellationToken).ConfigureAwait(false);
            return new PooledImageData(rented, rented, size);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(rented);
            throw;
        }
    }

    private void ReadBinary(EndianBinaryReader reader, UnityVersion version)
    {
        Name = reader.ReadAlignedString();

        if (version >= (2017, 3))
        {
            reader.Skip(4); // m_ForcedFallbackFormat
            reader.Skip(1); // m_DownscaleFallback
            if (version >= (2020, 2))
                reader.Skip(1); // m_IsAlphaChannelOptional
            reader.AlignStream(4);
        }

        Width = reader.ReadInt32();
        Height = reader.ReadInt32();
        CompleteImageSize = reader.ReadInt32();

        if (version >= (2020, 1))
            reader.Skip(4); // m_MipsStripped

        TextureFormat = (TextureFormat)reader.ReadInt32();

        if (version < (5, 2))
            MipCount = reader.ReadBoolean() ? 1 : 0;
        else
            MipCount = reader.ReadInt32();

        if (version >= (2, 6))
            reader.Skip(1); // m_IsReadable
        if (version >= (2020, 1))
            reader.Skip(1); // m_IsPreProcessed
        if (version >= (2019, 3) && version < (2022, 2))
            reader.Skip(1); // m_IgnoreMasterTextureLimit
        if (version >= (2022, 2))
        {
            reader.Skip(1); // m_IgnoreMipmapLimit
            reader.AlignStream(4);
            reader.SkipAlignedString(); // m_MipmapLimitGroupName
        }

        if (version >= (3, 0) && version <= (5, 4))
            reader.Skip(1); // m_ReadAllowed
        if (version >= (2018, 2))
            reader.Skip(1); // m_StreamingMipmaps
        reader.AlignStream(4);

        if (version >= (2018, 2))
            reader.Skip(4); // m_StreamingMipmapsPriority

        ImageCount = reader.ReadInt32();
        TextureDimension = reader.ReadInt32();

        // GLTextureSettings: m_FilterMode (4), m_Aniso (4), m_MipBias (4), m_WrapU (4)
        reader.Skip(16);
        if (version >= (2017, 1))
        {
            reader.Skip(8); // m_WrapV, m_WrapW
        }

        if (version >= (3, 0))
            reader.Skip(4); // m_LightmapFormat
        if (version >= (3, 5))
            reader.Skip(4); // m_ColorSpace

        if (version >= (2020, 2))
        {
            PlatformBlob = reader.ReadByteArray();
            reader.AlignStream(4);
        }

        ImageData = reader.ReadByteArray();
        reader.AlignStream(4);

        if (version >= (5, 3))
        {
            var offset = version >= (2020, 1) ? reader.ReadUInt64() : reader.ReadUInt32();
            var size = reader.ReadUInt32();
            var path = reader.ReadAlignedString();
            StreamData = new StreamingInfo(offset, size, path);
        }
    }

    private void ReadFromTypeTree(EndianBinaryReader reader, TypeTreeNode root)
    {
        foreach (var child in root.Children)
        {
            switch (child.Name)
            {
                case "m_Name":
                    Name = ReadStringNode(reader, child);
                    break;
                case "m_Width":
                    Width = ReadInt32Node(reader, child);
                    break;
                case "m_Height":
                    Height = ReadInt32Node(reader, child);
                    break;
                case "m_CompleteImageSize":
                    CompleteImageSize = ReadInt32Node(reader, child);
                    break;
                case "m_TextureFormat":
                    TextureFormat = (TextureFormat)ReadInt32Node(reader, child);
                    break;
                case "m_MipCount":
                    MipCount = ReadInt32Node(reader, child);
                    break;
                case "m_ImageCount":
                    ImageCount = ReadInt32Node(reader, child);
                    break;
                case "m_TextureDimension":
                    TextureDimension = ReadInt32Node(reader, child);
                    break;
                case "m_PlatformBlob":
                    PlatformBlob = ReadBytesNode(reader, child);
                    break;
                case "image data":
                    ImageData = ReadBytesNode(reader, child);
                    break;
                case "m_StreamData":
                    StreamData = ReadStreamingInfoNode(reader, child);
                    break;
                default:
                    SkipTypeTreeValue(reader, child);
                    break;
            }
        }

        if (root.IsAligned)
            reader.AlignStream(4);
    }

    private static string ReadStringNode(EndianBinaryReader reader, TypeTreeNode node)
    {
        if (node.Type == "string")
        {
            return reader.ReadAlignedString();
        }

        SkipTypeTreeValue(reader, node);
        return string.Empty;
    }

    private static int ReadInt32Node(EndianBinaryReader reader, TypeTreeNode node)
    {
        var value = node.Type switch
        {
            "SInt8" => (sbyte)reader.ReadByte(),
            "UInt8" or "char" => reader.ReadByte(),
            "short" or "SInt16" => reader.ReadInt16(),
            "unsigned short" or "UInt16" => reader.ReadUInt16(),
            "int" or "SInt32" => reader.ReadInt32(),
            "unsigned int" or "UInt32" or "Type*" => (int)reader.ReadUInt32(),
            "long long" or "SInt64" => (int)reader.ReadInt64(),
            "unsigned long long" or "UInt64" or "FileSize" => (int)reader.ReadUInt64(),
            "bool" => reader.ReadBoolean() ? 1 : 0,
            _ => ReadFallbackInt32(reader, node),
        };

        if (node.IsAligned)
            reader.AlignStream(4);
        return value;
    }

    private static int ReadFallbackInt32(EndianBinaryReader reader, TypeTreeNode node)
    {
        SkipTypeTreeValue(reader, node);
        return 0;
    }

    private static ulong ReadUInt64Node(EndianBinaryReader reader, TypeTreeNode node)
    {
        var value = node.Type switch
        {
            "unsigned long long" or "UInt64" or "FileSize" => reader.ReadUInt64(),
            "long long" or "SInt64" => (ulong)reader.ReadInt64(),
            "unsigned int" or "UInt32" or "Type*" => reader.ReadUInt32(),
            "int" or "SInt32" => (ulong)reader.ReadInt32(),
            _ => ReadFallbackUInt64(reader, node),
        };

        if (node.IsAligned)
            reader.AlignStream(4);
        return value;
    }

    private static ulong ReadFallbackUInt64(EndianBinaryReader reader, TypeTreeNode node)
    {
        SkipTypeTreeValue(reader, node);
        return 0UL;
    }

    private static uint ReadUInt32Node(EndianBinaryReader reader, TypeTreeNode node)
    {
        var value = node.Type switch
        {
            "unsigned int" or "UInt32" or "Type*" => reader.ReadUInt32(),
            "int" or "SInt32" => (uint)reader.ReadInt32(),
            "unsigned long long" or "UInt64" or "FileSize" => (uint)reader.ReadUInt64(),
            "long long" or "SInt64" => (uint)reader.ReadInt64(),
            _ => ReadFallbackUInt32(reader, node),
        };

        if (node.IsAligned)
            reader.AlignStream(4);
        return value;
    }

    private static uint ReadFallbackUInt32(EndianBinaryReader reader, TypeTreeNode node)
    {
        SkipTypeTreeValue(reader, node);
        return 0U;
    }

    private static byte[] ReadBytesNode(EndianBinaryReader reader, TypeTreeNode node)
    {
        var align = node.IsAligned;
        byte[] result;

        if (node.Type == "TypelessData")
        {
            result = reader.ReadByteArray();
        }
        else if (node.Children.Count == 1 && node.Children[0].Type == "Array")
        {
            var arrayNode = node.Children[0];
            if (arrayNode.IsAligned) align = true;
            result = ReadByteArrayNode(reader, arrayNode);
        }
        else if (node.Type == "Array")
        {
            result = ReadByteArrayNode(reader, node);
        }
        else
        {
            SkipTypeTreeValue(reader, node);
            return [];
        }

        if (align)
            reader.AlignStream(4);
        return result;
    }

    private static byte[] ReadByteArrayNode(EndianBinaryReader reader, TypeTreeNode arrayNode)
    {
        var count = reader.ReadInt32();
        if (count < 0)
            throw new InvalidDataException($"Negative TypeTree array count: {count}");

        var dataNode = arrayNode.Children[1];
        if (dataNode.Type is "UInt8" or "SInt8" or "char")
        {
            var bytes = reader.ReadBytes(count);
            if (arrayNode.IsAligned || dataNode.IsAligned)
                reader.AlignStream(4);
            return bytes;
        }

        for (var i = 0; i < count; i++)
            SkipTypeTreeValue(reader, dataNode);
        if (arrayNode.IsAligned)
            reader.AlignStream(4);
        return [];
    }

    private static StreamingInfo ReadStreamingInfoNode(EndianBinaryReader reader, TypeTreeNode node)
    {
        ulong offset = 0;
        uint size = 0;
        var path = string.Empty;

        foreach (var child in node.Children)
        {
            switch (child.Name)
            {
                case "offset":
                    offset = ReadUInt64Node(reader, child);
                    break;
                case "size":
                    size = ReadUInt32Node(reader, child);
                    break;
                case "path":
                    path = ReadStringNode(reader, child);
                    break;
                default:
                    SkipTypeTreeValue(reader, child);
                    break;
            }
        }

        if (node.IsAligned)
            reader.AlignStream(4);

        return new StreamingInfo(offset, size, path);
    }

    private static void SkipTypeTreeValue(EndianBinaryReader reader, TypeTreeNode node)
    {
        var align = node.IsAligned;

        switch (node.Type)
        {
            case "SInt8":
            case "UInt8":
            case "char":
            case "bool":
                reader.Skip(1);
                break;
            case "short":
            case "SInt16":
            case "unsigned short":
            case "UInt16":
                reader.Skip(2);
                break;
            case "int":
            case "SInt32":
            case "unsigned int":
            case "UInt32":
            case "Type*":
            case "float":
                reader.Skip(4);
                break;
            case "long long":
            case "SInt64":
            case "unsigned long long":
            case "UInt64":
            case "FileSize":
            case "double":
                reader.Skip(8);
                break;
            case "string":
                reader.SkipAlignedString();
                align = false;
                break;
            case "TypelessData":
                reader.SkipByteArray();
                break;
            default:
                if (node.Children.Count == 1 && node.Children[0].Type == "Array")
                {
                    var arrayNode = node.Children[0];
                    if (arrayNode.IsAligned) align = true;
                    SkipArray(reader, arrayNode);
                }
                else if (node.Type == "Array")
                {
                    SkipArray(reader, node);
                }
                else
                {
                    foreach (var child in node.Children)
                    {
                        SkipTypeTreeValue(reader, child);
                    }
                }

                break;
        }

        if (align)
            reader.AlignStream(4);
    }

    private static void SkipArray(EndianBinaryReader reader, TypeTreeNode arrayNode)
    {
        var count = reader.ReadInt32();
        if (count < 0)
            throw new InvalidDataException($"Negative TypeTree array count: {count}");

        var dataNode = arrayNode.Children[1];
        if (dataNode.Type is "UInt8" or "SInt8" or "char")
        {
            reader.Skip(count);
            if (arrayNode.IsAligned || dataNode.IsAligned)
                reader.AlignStream(4);
            return;
        }

        for (var i = 0; i < count; i++)
        {
            SkipTypeTreeValue(reader, dataNode);
        }

        if (arrayNode.IsAligned)
            reader.AlignStream(4);
    }
}
