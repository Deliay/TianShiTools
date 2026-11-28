using System.Buffers.Binary;

namespace BydTools.VFS.Wwise;

/// <summary>
/// A parsed entry found inside a Wwise BNK.
/// </summary>
public interface IBnkEntry
{
    uint Id { get; }
}

/// <summary>
/// A WEM media entry from the DIDX section.
/// <paramref name="Offset"/> is absolute within the source BNK byte array.
/// </summary>
public record DidxEntry(uint Id, uint Offset, uint Size) : IBnkEntry;

/// <summary>
/// A sound object entry from the HIRC section.
/// </summary>
public record HircEntry(uint Id, byte StreamType, uint SourceId) : IBnkEntry;

/// <summary>
/// A container object from the HIRC section (Random/Sequence Container,
/// Actor-Mixer, ...) referencing its child object ids.
/// </summary>
public record HircContainer(uint Id, IReadOnlyList<uint> Children) : IBnkEntry;

/// <summary>
/// Minimal Wwise BNK parser — extracts DIDX media entries and HIRC sound
/// objects by reading only the DIDX, DATA, and HIRC sections.
/// </summary>
public static class BnkParser
{
    /// <summary>
    /// A WEM file entry found inside a BNK.
    /// <paramref name="Offset"/> is absolute within the source BNK byte array.
    /// </summary>
    public record BnkWemEntry(uint Id, uint Offset, uint Size);

    /// <summary>
    /// Parses a BNK byte array and returns the embedded WEM entries.
    /// Scans sections in order; handles any section arrangement.
    /// </summary>
    public static List<BnkWemEntry> Parse(byte[] data)
    {
        ReadOnlySpan<byte> span = data;
        int position = 0;
        int didxStart = -1;
        uint didxSize = 0;
        long dataOffset = 0;

        while (position + 8 <= span.Length)
        {
            ReadOnlySpan<byte> sign = span.Slice(position, 4);
            uint sectionSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(position + 4, 4));
            int sectionStart = position + 8;

            if (sign.SequenceEqual("DIDX"u8))
            {
                didxStart = sectionStart;
                didxSize = sectionSize;
            }
            else if (sign.SequenceEqual("DATA"u8))
            {
                dataOffset = sectionStart;
            }

            position = sectionStart + (int)sectionSize;
        }

        if (dataOffset == 0 || didxStart < 0 || didxSize < 12)
            return [];

        int wemCount = (int)(didxSize / 12);
        var entries = new List<BnkWemEntry>(wemCount);
        int pos = didxStart;
        int end = Math.Min(didxStart + (int)didxSize, span.Length);

        for (int i = 0; i < wemCount && pos + 12 <= end; i++, pos += 12)
        {
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos, 4));
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos + 4, 4));
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos + 8, 4));
            entries.Add(new BnkWemEntry(id, (uint)(offset + dataOffset), size));
        }

        return entries;
    }

    /// <summary>
    /// Parses a BNK file on disk and writes the embedded WEM files
    /// to a subdirectory named after the BNK file.
    /// </summary>
    public static void ParseToFiles(string bnkFilePath)
    {
        byte[] data = File.ReadAllBytes(bnkFilePath);
        var entries = Parse(data);
        if (entries.Count == 0)
            return;

        string outputDir = Path.Combine(
            Path.GetDirectoryName(bnkFilePath) ?? ".",
            Path.GetFileNameWithoutExtension(bnkFilePath)
        );
        Directory.CreateDirectory(outputDir);

        foreach (var entry in entries)
        {
            string wemPath = Path.Combine(outputDir, $"{entry.Id}.wem");
            using var fs = File.Create(wemPath);
            fs.Write(data, (int)entry.Offset, (int)entry.Size);
        }
    }

    /// <summary>
    /// Parses a BNK byte span and returns the embedded entries.
    /// </summary>
    public static List<IBnkEntry> Parse(ReadOnlySpan<byte> data)
    {
        var entries = new List<IBnkEntry>();
        long dataOffset = 0;
        int position = 0;

        while (position + 8 <= data.Length)
        {
            ReadOnlySpan<byte> sign = data.Slice(position, 4);
            position += 4;
            uint sectionSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
            position += 4;
            int sectionStart = position;

            if (sign.SequenceEqual("DIDX"u8))
            {
                int wemCount = (int)(sectionSize / 12);
                entries.EnsureCapacity(entries.Count + wemCount);
                int maxEnd = Math.Min(sectionStart + (int)sectionSize, data.Length);
                for (int i = 0; i < wemCount && position + 12 <= maxEnd; i++)
                {
                    uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
                    position += 4;
                    uint offset = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
                    position += 4;
                    uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
                    position += 4;
                    entries.Add(new DidxEntry(id, offset, size));
                }
            }
            else if (sign.SequenceEqual("DATA"u8))
            {
                dataOffset = sectionStart;
            }
            else if (sign.SequenceEqual("HIRC"u8))
            {
                ParseHirc(entries, data, sectionStart);
            }

            long sectionEnd = sectionStart + (long)sectionSize;
            if (sectionEnd <= sectionStart)
                break;
            position = (int)((sectionEnd + 3) & ~3L);
        }

        if (dataOffset != 0)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] is DidxEntry didx)
                    entries[i] = didx with { Offset = (uint)(didx.Offset + dataOffset) };
            }
        }

        return entries;
    }

    private static void ParseHirc(List<IBnkEntry> entries, ReadOnlySpan<byte> data, int offset)
    {
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
        int position = offset + 4;

        for (uint i = 0; i < count && position + 9 <= data.Length; i++)
        {
            byte type = data[position];
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position + 1, 4));
            int objectStart = position + 5;
            if (objectStart + 4 > data.Length)
                break;

            uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(objectStart, 4));
            int objectEnd = Math.Min(objectStart + (int)size, data.Length);

            switch (type)
            {
                case 0x01: // Sound
                    if (objectStart + 8 <= data.Length)
                    {
                        byte streamType = data[objectStart + 5];
                        uint sourceId = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(objectStart + 6, 2));
                        entries.Add(new HircEntry(id, streamType, sourceId));
                    }
                    break;

                case 0x04: // Random/Sequence Container
                case 0x06: // Actor-Mixer
                    entries.Add(new HircContainer(id, ReadContainerChildren(data, objectStart, objectEnd, type == 0x04 ? 2 : 1)));
                    break;
            }

            int next = objectStart + (int)size;
            if (next <= objectStart)
                break;
            position = next;
        }
    }

    private static List<uint> ReadContainerChildren(ReadOnlySpan<byte> data, int objectStart, int objectEnd, int countWidth)
    {
        int position = objectStart + countWidth;
        if (position > objectEnd)
            return [];

        int count = countWidth == 2
            ? BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(objectStart, 2))
            : data[objectStart];

        var children = new List<uint>(Math.Min(count, (objectEnd - position) / 4));
        for (int i = 0; i < count && position + 4 <= objectEnd; i++)
        {
            children.Add(BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4)));
            position += 4;
        }
        return children;
    }

    /// <summary>
    /// Recursively expands a HIRC object id (sound, container, or event) to
    /// the media source ids it ultimately references.
    /// </summary>
    public static List<uint> ResolveSourceIds(IReadOnlyList<IBnkEntry> entries, uint rootId)
    {
        var index = new Dictionary<uint, IBnkEntry>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            index[entry.Id] = entry;
        }

        var result = new List<uint>();
        var visited = new HashSet<uint>();
        Resolve(index, rootId, result, visited);
        return result;
    }

    private static void Resolve(Dictionary<uint, IBnkEntry> index, uint id, List<uint> result, HashSet<uint> visited)
    {
        if (!visited.Add(id))
            return;
        if (!index.TryGetValue(id, out var entry))
            return;

        switch (entry)
        {
            case HircEntry sound:
                result.Add(sound.SourceId);
                break;

            case HircContainer container:
                foreach (uint child in container.Children)
                    Resolve(index, child, result, visited);
                break;
        }
    }
}
