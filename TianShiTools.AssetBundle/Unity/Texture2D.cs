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

    public byte[] GetImageData(IReadOnlyDictionary<string, Stream> resourceStreams)
    {
        if (ImageData.Length > 0)
            return ImageData;

        if (string.IsNullOrEmpty(StreamData.Path) || StreamData.Size == 0)
            return [];

        var fileName = Path.GetFileName(StreamData.Path);
        if (!resourceStreams.TryGetValue(fileName, out var stream))
            throw new FileNotFoundException($"Resource stream not found: {StreamData.Path}", fileName);

        stream.Position = (long)StreamData.Offset;
        var buffer = new byte[StreamData.Size];
        stream.ReadExactly(buffer);
        return buffer;
    }

    private void ReadBinary(EndianBinaryReader reader, UnityVersion version)
    {
        Name = reader.ReadAlignedString();

        if (version >= (2017, 3))
        {
            _ = reader.ReadInt32(); // m_ForcedFallbackFormat
            _ = reader.ReadBoolean(); // m_DownscaleFallback
            if (version >= (2020, 2))
                _ = reader.ReadBoolean(); // m_IsAlphaChannelOptional
            reader.AlignStream(4);
        }

        Width = reader.ReadInt32();
        Height = reader.ReadInt32();
        CompleteImageSize = reader.ReadInt32();

        if (version >= (2020, 1))
            _ = reader.ReadInt32(); // m_MipsStripped

        TextureFormat = (TextureFormat)reader.ReadInt32();

        if (version < (5, 2))
            MipCount = reader.ReadBoolean() ? 1 : 0;
        else
            MipCount = reader.ReadInt32();

        if (version >= (2, 6))
            _ = reader.ReadBoolean(); // m_IsReadable
        if (version >= (2020, 1))
            _ = reader.ReadBoolean(); // m_IsPreProcessed
        if (version >= (2019, 3) && version < (2022, 2))
            _ = reader.ReadBoolean(); // m_IgnoreMasterTextureLimit
        if (version >= (2022, 2))
        {
            _ = reader.ReadBoolean(); // m_IgnoreMipmapLimit
            reader.AlignStream(4);
            _ = reader.ReadAlignedString(); // m_MipmapLimitGroupName
        }

        if (version >= (3, 0) && version <= (5, 4))
            _ = reader.ReadBoolean(); // m_ReadAllowed
        if (version >= (2018, 2))
            _ = reader.ReadBoolean(); // m_StreamingMipmaps
        reader.AlignStream(4);

        if (version >= (2018, 2))
            _ = reader.ReadInt32(); // m_StreamingMipmapsPriority

        ImageCount = reader.ReadInt32();
        TextureDimension = reader.ReadInt32();

        // GLTextureSettings
        _ = reader.ReadInt32(); // m_FilterMode
        _ = reader.ReadInt32(); // m_Aniso
        _ = reader.ReadSingle(); // m_MipBias
        _ = reader.ReadInt32(); // m_WrapU
        if (version >= (2017, 1))
        {
            _ = reader.ReadInt32(); // m_WrapV
            _ = reader.ReadInt32(); // m_WrapW
        }

        if (version >= (3, 0))
            _ = reader.ReadInt32(); // m_LightmapFormat
        if (version >= (3, 5))
            _ = reader.ReadInt32(); // m_ColorSpace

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
        var values = (Dictionary<string, object?>)ReadTypeTreeValue(reader, root)!;

        if (values.TryGetValue("m_Name", out var nameObj) && nameObj is string name)
            Name = name;
        if (values.TryGetValue("m_Width", out var widthObj))
            Width = Convert.ToInt32(widthObj);
        if (values.TryGetValue("m_Height", out var heightObj))
            Height = Convert.ToInt32(heightObj);
        if (values.TryGetValue("m_CompleteImageSize", out var completeSizeObj))
            CompleteImageSize = Convert.ToInt32(completeSizeObj);
        if (values.TryGetValue("m_TextureFormat", out var formatObj))
            TextureFormat = (TextureFormat)Convert.ToInt32(formatObj);
        if (values.TryGetValue("m_MipCount", out var mipCountObj))
            MipCount = Convert.ToInt32(mipCountObj);
        if (values.TryGetValue("m_ImageCount", out var imageCountObj))
            ImageCount = Convert.ToInt32(imageCountObj);
        if (values.TryGetValue("m_TextureDimension", out var dimObj))
            TextureDimension = Convert.ToInt32(dimObj);
        if (values.TryGetValue("m_PlatformBlob", out var blobObj) && blobObj is byte[] blob)
            PlatformBlob = blob;
        if (values.TryGetValue("image data", out var imgObj) && imgObj is byte[] imgData)
            ImageData = imgData;

        if (values.TryGetValue("m_StreamData", out var streamObj) && streamObj is Dictionary<string, object?> sd)
        {
            var offset = sd.TryGetValue("offset", out var offObj) ? Convert.ToUInt64(offObj) : 0UL;
            var size = sd.TryGetValue("size", out var szObj) ? Convert.ToUInt32(szObj) : 0U;
            var path = sd.TryGetValue("path", out var pObj) && pObj is string p ? p : string.Empty;
            StreamData = new StreamingInfo(offset, size, path);
        }
    }

    private static object? ReadTypeTreeValue(EndianBinaryReader reader, TypeTreeNode node)
    {
        var align = node.IsAligned;
        object? value;

        switch (node.Type)
        {
            case "SInt8":
                value = (sbyte)reader.ReadByte();
                break;
            case "UInt8":
            case "char":
                value = reader.ReadByte();
                break;
            case "short":
            case "SInt16":
                value = reader.ReadInt16();
                break;
            case "unsigned short":
            case "UInt16":
                value = reader.ReadUInt16();
                break;
            case "int":
            case "SInt32":
                value = reader.ReadInt32();
                break;
            case "unsigned int":
            case "UInt32":
            case "Type*":
                value = reader.ReadUInt32();
                break;
            case "long long":
            case "SInt64":
                value = reader.ReadInt64();
                break;
            case "unsigned long long":
            case "UInt64":
            case "FileSize":
                value = reader.ReadUInt64();
                break;
            case "float":
                value = reader.ReadSingle();
                break;
            case "double":
                value = reader.ReadDouble();
                break;
            case "bool":
                value = reader.ReadBoolean();
                break;
            case "string":
                value = reader.ReadAlignedString();
                align = false;
                break;
            case "TypelessData":
                value = reader.ReadByteArray();
                break;
            default:
                if (node.Children.Count == 1 && node.Children[0].Type == "Array")
                {
                    var arrayNode = node.Children[0];
                    if (arrayNode.IsAligned) align = true;
                    value = ReadArray(reader, arrayNode);
                }
                else if (node.Type == "Array")
                {
                    value = ReadArray(reader, node);
                }
                else
                {
                    var dict = new Dictionary<string, object?>(node.Children.Count);
                    foreach (var child in node.Children)
                    {
                        dict[child.Name] = ReadTypeTreeValue(reader, child);
                    }

                    value = dict;
                }

                break;
        }

        if (align)
            reader.AlignStream(4);

        return value;
    }

    private static object ReadArray(EndianBinaryReader reader, TypeTreeNode arrayNode)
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

        var list = new List<object?>(count);
        for (var i = 0; i < count; i++)
        {
            list.Add(ReadTypeTreeValue(reader, dataNode));
        }

        if (arrayNode.IsAligned)
            reader.AlignStream(4);
        return list;
    }
}
