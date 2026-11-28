using System.Buffers.Binary;

namespace TianShiTools.AssetBundle.Unity;

public readonly record struct UnityVersion(int Major, int Minor, int Build) : IComparable<UnityVersion>
{
    public static UnityVersion Parse(string? versionString)
    {
        if (string.IsNullOrWhiteSpace(versionString))
            return default;

        var span = versionString.AsSpan();
        var i = 0;

        // Find first digit sequence matching (\d+)\.(\d+)\.(\d+)
        while (i < span.Length)
        {
            while (i < span.Length && !char.IsAsciiDigit(span[i]))
                i++;
            if (i >= span.Length)
                return default;

            var start = i;
            if (TryReadDigits(span, ref i, out var major) &&
                i < span.Length && span[i] == '.' &&
                TryReadDotDigits(span, ref i, out var minor) &&
                i < span.Length && span[i] == '.' &&
                TryReadDotDigits(span, ref i, out var build))
            {
                return new UnityVersion(major, minor, build);
            }

            i = start + 1;
        }

        return default;
    }

    private static bool TryReadDotDigits(ReadOnlySpan<char> span, ref int index, out int value)
    {
        index++; // skip '.'
        return TryReadDigits(span, ref index, out value);
    }

    private static bool TryReadDigits(ReadOnlySpan<char> span, ref int index, out int value)
    {
        var start = index;
        while (index < span.Length && char.IsAsciiDigit(span[index]))
            index++;

        if (index == start)
        {
            value = 0;
            return false;
        }

        return int.TryParse(span[start..index], out value);
    }

    public int CompareTo(UnityVersion other)
    {
        var cmp = Major.CompareTo(other.Major);
        if (cmp != 0) return cmp;
        cmp = Minor.CompareTo(other.Minor);
        return cmp != 0 ? cmp : Build.CompareTo(other.Build);
    }

    public static bool operator >=(UnityVersion a, (int Major, int Minor) b) =>
        a.Major > b.Major || (a.Major == b.Major && a.Minor >= b.Minor);

    public static bool operator <(UnityVersion a, (int Major, int Minor) b) => !(a >= b);

    public static bool operator <=(UnityVersion a, (int Major, int Minor) b) =>
        a.Major < b.Major || (a.Major == b.Major && a.Minor <= b.Minor);

    public static bool operator >(UnityVersion a, (int Major, int Minor) b) => !(a <= b);
}

public sealed class SerializedType
{
    public int ClassId { get; init; }
    public bool IsStrippedType { get; init; }
    public short ScriptTypeIndex { get; set; } = -1;
    public TypeTreeNode? RootNode { get; set; }
    public List<byte[]> RefHashes { get; set; } = [];
}

public sealed class SerializedObjectInfo
{
    public long PathId { get; init; }
    public long ByteStart { get; init; }
    public uint ByteSize { get; init; }
    public int TypeId { get; init; }
    public int ClassId { get; init; }
    public SerializedType? SerializedType { get; init; }
}

public sealed class SerializedFile
{
    private readonly record struct Hash128Key(ulong Lo, ulong Hi)
    {
        public static Hash128Key FromBytes(ReadOnlySpan<byte> bytes) =>
            new(BinaryPrimitives.ReadUInt64LittleEndian(bytes), BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]));
    }

    public string Name { get; }
    public EndianBinaryReader Reader { get; }
    public uint HeaderVersion { get; }
    public long DataOffset { get; }
    public bool IsBigEndian { get; }
    public string UnityVersionString { get; }
    public UnityVersion Version { get; }
    public int TargetPlatform { get; }
    public bool EnableTypeTree { get; }
    public IReadOnlyList<SerializedType> Types { get; }
    public IReadOnlyList<SerializedObjectInfo> Objects { get; }

    public SerializedFile(EndianBinaryReader reader, string name)
    {
        Name = name;
        Reader = reader;
        reader.IsBigEndian = true;
        reader.Position = 0;

        var metadataSize = (long)reader.ReadUInt32();
        var fileSize = (long)reader.ReadUInt32();
        var version = reader.ReadUInt32();
        var dataOffset = (long)reader.ReadUInt32();

        bool isBigEndian;
        if (version >= 9)
        {
            isBigEndian = reader.ReadBoolean();
            reader.Skip(3); // reserved
            if (version >= 22)
            {
                metadataSize = reader.ReadUInt32();
                fileSize = reader.ReadInt64();
                dataOffset = reader.ReadInt64();
                reader.Skip(8); // unknown
            }
        }
        else
        {
            reader.Position = fileSize - metadataSize;
            isBigEndian = reader.ReadBoolean();
        }

        HeaderVersion = version;
        DataOffset = dataOffset;
        IsBigEndian = isBigEndian;
        reader.IsBigEndian = isBigEndian;

        UnityVersionString = version >= 7 ? reader.ReadStringToNull() : "2.5.0f5";
        Version = UnityVersion.Parse(UnityVersionString);
        TargetPlatform = version >= 8 ? reader.ReadInt32() : 0;
        EnableTypeTree = version < 13 || reader.ReadBoolean();

        var typeCount = reader.ReadInt32();
        var types = new List<SerializedType>(typeCount);
        for (var i = 0; i < typeCount; i++)
        {
            types.Add(ReadSerializedType(reader, (int)version, EnableTypeTree, isRefType: false));
        }

        Types = types;

        var bigIdEnabled = version is >= 7 and < 14 ? reader.ReadInt32() : 0;

        var objectCount = reader.ReadInt32();
        var objects = new List<SerializedObjectInfo>(objectCount);
        for (var i = 0; i < objectCount; i++)
        {
            long pathId;
            if (bigIdEnabled != 0)
            {
                pathId = reader.ReadInt64();
            }
            else if (version < 14)
            {
                pathId = reader.ReadInt32();
            }
            else
            {
                reader.AlignStream(4);
                pathId = reader.ReadInt64();
            }

            var byteStart = version >= 22 ? reader.ReadInt64() : reader.ReadUInt32();
            byteStart += dataOffset;
            var byteSize = reader.ReadUInt32();
            var typeId = reader.ReadInt32();

            SerializedType? serializedType = null;
            int classId;
            if (version < 16)
            {
                classId = reader.ReadUInt16();
                for (var t = 0; t < types.Count; t++)
                {
                    if (types[t].ClassId == typeId)
                    {
                        serializedType = types[t];
                        break;
                    }
                }
            }
            else
            {
                serializedType = types[typeId];
                classId = serializedType.ClassId;
            }

            if (version < 11)
                reader.Skip(2); // isDestroyed
            if (version is >= 11 and < 17)
            {
                var scriptTypeIndex = reader.ReadInt16();
                if (serializedType is not null)
                    serializedType.ScriptTypeIndex = scriptTypeIndex;
            }

            if (version is 15 or 16)
                reader.Skip(1); // stripped

            objects.Add(new SerializedObjectInfo
            {
                PathId = pathId,
                ByteStart = byteStart,
                ByteSize = byteSize,
                TypeId = typeId,
                ClassId = classId,
                SerializedType = serializedType,
            });
        }

        Objects = objects;

        // Read scripts, externals, refTypes, and shared subtrees (needed if version >= 26 uses shared subtrees)
        if (version >= 26)
        {
            var scriptCount = reader.ReadInt32();
            for (var i = 0; i < scriptCount; i++)
            {
                reader.Skip(4);
                reader.AlignStream(4);
                reader.Skip(8);
            }

            var externalCount = reader.ReadInt32();
            for (var i = 0; i < externalCount; i++)
            {
                reader.SkipStringToNull();
                reader.Skip(20); // 16-byte GUID + 4-byte int
                reader.SkipStringToNull();
            }

            var refTypeCount = reader.ReadInt32();
            for (var i = 0; i < refTypeCount; i++)
            {
                _ = ReadSerializedType(reader, (int)version, EnableTypeTree, isRefType: true);
            }

            var sharedSubtreeCount = reader.ReadInt32();
            var subtrees = new Dictionary<Hash128Key, (TypeTreeNode? Node, List<byte[]> RefHashes)>(sharedSubtreeCount);
            for (var i = 0; i < sharedSubtreeCount; i++)
            {
                var (hash, node, refHashes) = TypeTreeNode.ParseNodeInfoHandler(reader);
                subtrees[Hash128Key.FromBytes(hash)] = (node, refHashes);
            }

            ResolveSharedSubtrees(types, subtrees);
        }
    }

    public static bool LooksLikeSerializedFile(EndianBinaryReader reader, string name)
    {
        if (name.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".resource", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".config", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (reader.Length < 20)
            return false;

        var oldPos = reader.Position;
        var oldBe = reader.IsBigEndian;
        try
        {
            reader.Position = 0;
            reader.IsBigEndian = true;
            var metadataSize = (long)reader.ReadUInt32();
            var fileSize = (long)reader.ReadUInt32();
            var version = reader.ReadUInt32();
            var dataOffset = (long)reader.ReadUInt32();

            if (version >= 22)
            {
                if (reader.Length < 48)
                    return false;
                reader.Skip(4);
                metadataSize = reader.ReadUInt32();
                fileSize = reader.ReadInt64();
                dataOffset = reader.ReadInt64();
                reader.Skip(8);
            }

            if (version == 0 || version > 100)
                return false;
            if (fileSize <= 0 || fileSize > reader.Length)
                return false;
            if (metadataSize <= 0 || metadataSize > fileSize)
                return false;
            if (dataOffset < 0 || dataOffset > fileSize)
                return false;

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            reader.IsBigEndian = oldBe;
            reader.Position = oldPos;
        }
    }

    private static SerializedType ReadSerializedType(EndianBinaryReader reader, int version, bool enableTypeTree, bool isRefType)
    {
        var classId = reader.ReadInt32();
        var isStripped = version >= 16 && reader.ReadBoolean();
        short scriptTypeIndex = version >= 17 ? reader.ReadInt16() : (short)-1;

        if (version >= 13)
        {
            if ((isRefType && scriptTypeIndex >= 0) ||
                (version < 16 && classId < 0) ||
                (version >= 16 && classId == 114))
            {
                reader.Skip(16); // scriptId
            }

            reader.Skip(16); // oldTypeHash
        }

        TypeTreeNode? rootNode = null;
        List<byte[]> refHashes = [];
        if (enableTypeTree)
        {
            if (version >= 23)
            {
                (_, rootNode, refHashes) = TypeTreeNode.ParseNodeInfoHandler(reader);
            }
            else if (version >= 12 || version == 10)
            {
                rootNode = TypeTreeNode.ParseBlob(reader, version);
            }
            else
            {
                rootNode = TypeTreeNode.ParseLegacy(reader, version);
            }

            if (version >= 21)
            {
                if (isRefType)
                {
                    reader.SkipStringToNull(); // className
                    reader.SkipStringToNull(); // namespace
                    reader.SkipStringToNull(); // assemblyName
                }
                else
                {
                    reader.SkipInt32Array(); // typeDependencies
                }
            }
        }

        return new SerializedType
        {
            ClassId = classId,
            IsStrippedType = isStripped,
            ScriptTypeIndex = scriptTypeIndex,
            RootNode = rootNode,
            RefHashes = refHashes,
        };
    }

    private static void ResolveSharedSubtrees(
        List<SerializedType> types,
        Dictionary<Hash128Key, (TypeTreeNode? Node, List<byte[]> RefHashes)> subtrees)
    {
        var resolved = new Dictionary<Hash128Key, List<TypeTreeNode>>();

        void ResolveNode(TypeTreeNode node, List<byte[]> hashes)
        {
            foreach (var child in node.Children)
            {
                ResolveNode(child, hashes);
            }

            if ((node.TypeFlags & 32) == 0)
                return;

            var hashIndex = (int)node.RefTypeHash;
            if (hashIndex < 0 || hashIndex >= hashes.Count)
                return;

            var key = Hash128Key.FromBytes(hashes[hashIndex]);
            if (!resolved.TryGetValue(key, out var children))
            {
                if (subtrees.TryGetValue(key, out var entry) && entry.Node is not null)
                {
                    ResolveNode(entry.Node, entry.RefHashes);
                    children = entry.Node.Children;
                }
                else
                {
                    children = [];
                }

                resolved[key] = children;
            }

            node.Children = children;
        }

        foreach (var type in types)
        {
            if (type.RootNode is not null)
                ResolveNode(type.RootNode, type.RefHashes);
        }
    }
}
