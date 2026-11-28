using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Text;

namespace TianShiTools.AssetBundle.Unity;

public sealed class TypeTreeNode
{
    public int Level { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int ByteSize { get; set; }
    public int Index { get; set; }
    public int TypeFlags { get; set; }
    public int Version { get; set; }
    public int MetaFlag { get; set; }
    public ulong RefTypeHash { get; set; }
    public List<TypeTreeNode> Children { get; set; } = [];

    public bool IsAligned => (MetaFlag & 0x4000) != 0;

    public static TypeTreeNode ParseLegacy(EndianBinaryReader reader, int version)
    {
        var dummyRoot = new TypeTreeNode { Level = -1 };
        var stack = new Stack<(TypeTreeNode Parent, int Remaining)>();
        stack.Push((dummyRoot, 1));

        while (stack.Count > 0)
        {
            var (parent, remaining) = stack.Pop();
            if (remaining > 1)
                stack.Push((parent, remaining - 1));

            var node = new TypeTreeNode
            {
                Level = parent.Level + 1,
                Type = reader.ReadStringToNull(),
                Name = reader.ReadStringToNull(),
                ByteSize = reader.ReadInt32(),
            };
            if (version == 2)
                reader.Skip(4); // variableCount
            if (version != 3)
                node.Index = reader.ReadInt32();
            node.TypeFlags = reader.ReadInt32();
            node.Version = reader.ReadInt32();
            if (version != 3)
                node.MetaFlag = reader.ReadInt32();

            parent.Children.Add(node);
            var childCount = reader.ReadInt32();
            if (childCount > 0)
                stack.Push((node, childCount));
        }

        return dummyRoot.Children.Count > 0 ? dummyRoot.Children[0] : dummyRoot;
    }

    public static TypeTreeNode ParseBlob(EndianBinaryReader reader, int version)
    {
        var nodeCount = reader.ReadInt32();
        var stringBufferSize = reader.ReadInt32();

        var nodeSize = version >= 19 ? 32 : 24;
        var rawNodesLen = nodeCount * nodeSize;
        var rawNodesPool = rawNodesLen > 0 ? ArrayPool<byte>.Shared.Rent(rawNodesLen) : null;
        var stringBufferPool = stringBufferSize > 0 ? ArrayPool<byte>.Shared.Rent(stringBufferSize) : null;

        try
        {
            var rawNodesSpan = rawNodesPool is not null ? rawNodesPool.AsSpan(0, rawNodesLen) : Span<byte>.Empty;
            var stringBufferSpan = stringBufferPool is not null ? stringBufferPool.AsSpan(0, stringBufferSize) : Span<byte>.Empty;

            if (rawNodesLen > 0)
                reader.ReadExactly(rawNodesSpan);
            if (stringBufferSize > 0)
                reader.ReadExactly(stringBufferSpan);

            var isBe = reader.IsBigEndian;

            var fakeRoot = new TypeTreeNode { Level = -1 };
            var stack = new Stack<TypeTreeNode>();
            stack.Push(fakeRoot);
            var parent = fakeRoot;
            var prev = fakeRoot;

            for (var i = 0; i < nodeCount; i++)
            {
                var span = rawNodesSpan.Slice(i * nodeSize, nodeSize);
                var nodeVersion = isBe ? BinaryPrimitives.ReadInt16BigEndian(span) : BinaryPrimitives.ReadInt16LittleEndian(span);
                var level = span[2];
                var typeFlags = span[3];
                var typeStrOffset = isBe ? BinaryPrimitives.ReadUInt32BigEndian(span[4..]) : BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
                var nameStrOffset = isBe ? BinaryPrimitives.ReadUInt32BigEndian(span[8..]) : BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);
                var byteSize = isBe ? BinaryPrimitives.ReadInt32BigEndian(span[12..]) : BinaryPrimitives.ReadInt32LittleEndian(span[12..]);
                var index = isBe ? BinaryPrimitives.ReadInt32BigEndian(span[16..]) : BinaryPrimitives.ReadInt32LittleEndian(span[16..]);
                var metaFlag = isBe ? BinaryPrimitives.ReadInt32BigEndian(span[20..]) : BinaryPrimitives.ReadInt32LittleEndian(span[20..]);
                ulong refTypeHash = 0;
                if (version >= 19)
                    refTypeHash = isBe ? BinaryPrimitives.ReadUInt64BigEndian(span[24..]) : BinaryPrimitives.ReadUInt64LittleEndian(span[24..]);

                var node = new TypeTreeNode
                {
                    Version = nodeVersion,
                    Level = level,
                    TypeFlags = typeFlags,
                    Type = ReadString(stringBufferSpan, typeStrOffset),
                    Name = ReadString(stringBufferSpan, nameStrOffset),
                    ByteSize = byteSize,
                    Index = index,
                    MetaFlag = metaFlag,
                    RefTypeHash = refTypeHash,
                };

                if (node.Level > prev.Level)
                {
                    stack.Push(parent);
                    parent = prev;
                }
                else if (node.Level < prev.Level)
                {
                    while (node.Level <= parent.Level)
                    {
                        parent = stack.Pop();
                    }
                }

                parent.Children.Add(node);
                prev = node;
            }

            return fakeRoot.Children.Count > 0 ? fakeRoot.Children[0] : fakeRoot;
        }
        finally
        {
            if (rawNodesPool is not null)
                ArrayPool<byte>.Shared.Return(rawNodesPool);
            if (stringBufferPool is not null)
                ArrayPool<byte>.Shared.Return(stringBufferPool);
        }
    }

    private static string ReadString(ReadOnlySpan<byte> stringBuffer, uint offsetVal)
    {
        if ((offsetVal & 0x80000000u) == 0)
        {
            var start = (int)offsetVal;
            if ((uint)start >= (uint)stringBuffer.Length)
                return string.Empty;
            var slice = stringBuffer[start..];
            var end = slice.IndexOf((byte)0);
            if (end >= 0) slice = slice[..end];
            return Encoding.UTF8.GetString(slice);
        }

        var commonOffset = (int)(offsetVal & 0x7FFFFFFFu);
        return CommonStrings.TryGetValue(commonOffset, out var s) ? s : commonOffset.ToString();
    }

    public static (byte[] Hash, TypeTreeNode? Node, List<byte[]> RefHashes) ParseNodeInfoHandler(EndianBinaryReader reader)
    {
        var hash = reader.ReadBytes(16);
        var serializedSize = reader.ReadUInt32();
        if (serializedSize < 8)
            return (hash, null, []);

        Span<byte> magic = stackalloc byte[4];
        reader.ReadExactly(magic);
        if (!magic.SequenceEqual("mhtt"u8))
            throw new InvalidDataException("Invalid type tree blob magic");

        var version = reader.ReadInt32();
        var node = ParseBlob(reader, version);
        var refHashCount = reader.ReadUInt32();
        var refHashes = new List<byte[]>((int)refHashCount);
        for (var i = 0; i < refHashCount; i++)
        {
            refHashes.Add(reader.ReadBytes(16));
        }

        return (hash, node, refHashes);
    }

    // Standard Unity CommonString table offsets
    private static readonly FrozenDictionary<int, string> CommonStrings = new Dictionary<int, string>
    {
        [0] = "AABB", [5] = "AnimationClip", [19] = "AnimationCurve", [34] = "AnimationState",
        [49] = "Array", [55] = "Base", [60] = "BitField", [69] = "bitset",
        [76] = "bool", [81] = "char", [86] = "ColorRGBA", [96] = "Component",
        [106] = "data", [111] = "deque", [117] = "double", [124] = "dynamic_array",
        [138] = "FastPropertyName", [155] = "first", [161] = "float", [167] = "Font",
        [172] = "GameObject", [183] = "Generic Mono", [196] = "GradientNEW", [208] = "GUID",
        [213] = "GUIStyle", [222] = "int", [226] = "list", [231] = "long long",
        [241] = "map", [245] = "Matrix4x4f", [256] = "MdFour", [263] = "MonoBehaviour",
        [277] = "MonoScript", [288] = "m_ByteSize", [299] = "m_Curve", [307] = "m_EditorClassIdentifier",
        [331] = "m_EditorHideFlags", [349] = "m_Enabled", [359] = "m_ExtensionPtr", [374] = "m_GameObject",
        [387] = "m_Index", [395] = "m_IsArray", [405] = "m_IsStatic", [416] = "m_MetaFlag",
        [427] = "m_Name", [434] = "m_ObjectHideFlags", [452] = "m_PrefabInternal", [469] = "m_PrefabParentObject",
        [490] = "m_Script", [499] = "m_StaticEditorFlags", [519] = "m_Type", [526] = "m_Version",
        [536] = "Object", [543] = "pair", [548] = "PPtr<Component>", [564] = "PPtr<GameObject>",
        [581] = "PPtr<Material>", [596] = "PPtr<MonoBehaviour>", [616] = "PPtr<MonoScript>", [633] = "PPtr<Object>",
        [646] = "PPtr<Prefab>", [659] = "PPtr<Sprite>", [672] = "PPtr<TextAsset>", [688] = "PPtr<Texture>",
        [702] = "PPtr<Texture2D>", [718] = "PPtr<Transform>", [734] = "Prefab", [741] = "Quaternionf",
        [753] = "Rectf", [759] = "RectInt", [767] = "RectOffset", [778] = "second",
        [785] = "set", [789] = "short", [795] = "size", [800] = "SInt16",
        [807] = "SInt32", [814] = "SInt64", [821] = "SInt8", [827] = "staticvector",
        [840] = "string", [847] = "TextAsset", [857] = "TextMesh", [866] = "Texture",
        [874] = "Texture2D", [884] = "Transform", [894] = "TypelessData", [907] = "UInt16",
        [914] = "UInt32", [921] = "UInt64", [928] = "UInt8", [934] = "unsigned int",
        [947] = "unsigned long long", [966] = "unsigned short", [981] = "vector", [988] = "Vector2f",
        [997] = "Vector3f", [1006] = "Vector4f", [1015] = "m_ScriptingClassIdentifier", [1042] = "Gradient",
        [1051] = "Type*", [1057] = "int2_storage", [1070] = "int3_storage", [1083] = "BoundsInt",
        [1093] = "m_CorrespondingSourceObject", [1121] = "m_PrefabInstance", [1138] = "m_PrefabAsset", [1152] = "FileSize",
        [1161] = "Hash128",
    }.ToFrozenDictionary();
}
