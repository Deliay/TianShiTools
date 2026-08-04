using System.Buffers.Binary;
using FileFormat.WwiseBnk;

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
/// <paramref name="StreamType"/> is 0 = embedded, 1 = streamed from memory,
/// 2 = streamed from disk. <paramref name="SourceId"/> references the
/// media id listed in DIDX.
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
        using var reader = new BinaryReader(new MemoryStream(data));

        long dataOffset = 0;
        var entries = new List<BnkWemEntry>();

        while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
        {
            string sign = ReadSignature(reader);
            uint sectionSize = reader.ReadUInt32();
            long sectionStart = reader.BaseStream.Position;

            if (sign == "DIDX")
            {
                int wemCount = (int)(sectionSize / 12);
                for (int i = 0; i < wemCount; i++)
                {
                    uint id = reader.ReadUInt32();
                    uint offset = reader.ReadUInt32();
                    uint size = reader.ReadUInt32();
                    entries.Add(new BnkWemEntry(id, offset, size));
                }
            }
            else if (sign == "DATA")
            {
                dataOffset = reader.BaseStream.Position;
            }

            reader.BaseStream.Position = sectionStart + sectionSize;
        }

        if (dataOffset == 0 || entries.Count == 0)
            return [];

        for (int i = 0; i < entries.Count; i++)
            entries[i] = entries[i] with { Offset = (uint)(entries[i].Offset + dataOffset) };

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
    /// Recognizes the standard Wwise chunk set (BKHD, DIDX, DATA, HIRC,
    /// INIT, STID, PLAT, STMG, ...); unknown chunks are skipped by size.
    /// Chunk boundaries are aligned to 4 bytes as per the BNK spec.
    /// </summary>
    public static List<IBnkEntry> Parse(ReadOnlySpan<byte> data)
    {
        var entries = new List<IBnkEntry>();
        long dataOffset = 0;
        int position = 0;

        while (position + 8 <= data.Length)
        {
            string sign = ReadSignature(data, position);
            position += 4;
            uint sectionSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
            position += 4;
            int sectionStart = position;

            switch (sign)
            {
                case "DIDX":
                    int wemCount = (int)(sectionSize / 12);
                    for (int i = 0; i < wemCount && position + 12 <= sectionStart + (int)sectionSize && position + 12 <= data.Length; i++)
                    {
                        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
                        position += 4;
                        uint offset = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
                        position += 4;
                        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4));
                        position += 4;
                        entries.Add(new DidxEntry(id, offset, size));
                    }
                    break;

                case "DATA":
                    dataOffset = sectionStart;
                    break;

                case "HIRC":
                    ParseHirc(entries, data, sectionStart);
                    break;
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
        var children = new List<uint>();
        int position = objectStart + countWidth;
        if (position > objectEnd)
            return children;

        int count = countWidth == 2
            ? BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(objectStart, 2))
            : data[objectStart];

        for (int i = 0; i < count && position + 4 <= objectEnd; i++)
        {
            children.Add(BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4)));
            position += 4;
        }
        return children;
    }

    /// <summary>
    /// Recursively expands a HIRC object id (sound, container, or event) to
    /// the media source ids it ultimately references, following container
    /// children and resolving sounds to their <see cref="HircEntry.SourceId"/>.
    /// </summary>
    public static List<uint> ResolveSourceIds(IReadOnlyList<IBnkEntry> entries, uint rootId)
    {
        var index = new Dictionary<uint, IBnkEntry>();
        foreach (var entry in entries)
            index[entry.Id] = entry;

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

    private static string ReadSignature(ReadOnlySpan<byte> data, int position)
    {
        Span<char> chars = stackalloc char[4];
        for (int i = 0; i < 4; i++)
            chars[i] = (char)data[position + i];
        return new string(chars);
    }

    private static string ReadSignature(BinaryReader reader)
    {
        Span<char> chars = stackalloc char[4];
        for (int i = 0; i < 4; i++)
            chars[i] = (char)reader.ReadByte();
        return new string(chars);
    }
}
