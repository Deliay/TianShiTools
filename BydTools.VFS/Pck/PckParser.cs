using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Text;

namespace BydTools.VFS.Pck;

/// <summary>
/// PCK (AKPK) archive parser with VFS encryption support.
/// Parses the header into structured sectors (languages, banks, sounds, externals)
/// and provides decrypted file data extraction.
/// </summary>
public class PckParser
{
    public const uint AKPK_MAGIC = 0x4B504B41; // "AKPK" little-endian
    private const uint CONST_M = 0x04E11C23;
    private const uint CONST_X = 0x9C5A0B29;

    private readonly Stream _file;
    private bool _isVfsEncrypted;

    public PckParser(Stream fileStream)
    {
        _file = fileStream ?? throw new ArgumentNullException(nameof(fileStream));
    }

    /// <summary>
    /// Whether the underlying PCK file uses VFS encryption.
    /// Only valid after <see cref="ParseAsync"/> has been called.
    /// </summary>
    public bool IsVfsEncrypted => _isVfsEncrypted;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint GenerateKey(uint counter)
    {
        unchecked
        {
            uint val = ((counter & 0xFF) ^ CONST_X) * CONST_M;
            val = (val ^ ((counter >> 8) & 0xFF)) * CONST_M;
            val = (val ^ ((counter >> 16) & 0xFF)) * CONST_M;
            val = (val ^ (counter >> 24)) * CONST_M;
            return val;
        }
    }

    /// <summary>
    /// XOR-deciphers data in-place using a counter-based key derived from <paramref name="seed"/>.
    /// </summary>
    public static void DecipherInplace(Span<byte> data, uint seed, int offsetToFileStart)
    {
        if (data.Length == 0)
            return;

        int pos = 0;
        uint baseCounter = unchecked(seed + (uint)(offsetToFileStart >> 2));
        int alignedOffset = offsetToFileStart & 0b11;

        // Head: handle misaligned beginning
        if (alignedOffset > 0)
        {
            uint key = GenerateKey(baseCounter);
            Span<byte> keyBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(keyBytes, key);
            int bytesLeading = Math.Min(4 - alignedOffset, data.Length);
            for (int i = 0; i < bytesLeading; i++)
                data[pos++] ^= keyBytes[alignedOffset + i];
            baseCounter++;
        }

        // Body: aligned 4-byte blocks
        int alignedSize = (data.Length - pos) & ~0b11;
        int numBlocks = alignedSize >> 2;
        if (numBlocks > 0)
        {
            Span<byte> body = data.Slice(pos, alignedSize);
            if (BitConverter.IsLittleEndian)
            {
                Span<uint> words = MemoryMarshal.Cast<byte, uint>(body);
                int blockIdx = 0;

                if (Vector256.IsHardwareAccelerated && numBlocks >= 8)
                {
                    var vM = Vector256.Create(CONST_M);
                    var vX = Vector256.Create(CONST_X);
                    var vFF = Vector256.Create(0xFFu);
                    var vStep = Vector256.Create(8u);
                    var c = Vector256.Create(
                        baseCounter,
                        baseCounter + 1,
                        baseCounter + 2,
                        baseCounter + 3,
                        baseCounter + 4,
                        baseCounter + 5,
                        baseCounter + 6,
                        baseCounter + 7
                    );

                    ref uint wordRef = ref MemoryMarshal.GetReference(words);
                    int vecEnd = numBlocks - (numBlocks & 7);
                    for (; blockIdx < vecEnd; blockIdx += 8)
                    {
                        var v = ((c & vFF) ^ vX) * vM;
                        v = (v ^ (Vector256.ShiftRightLogical(c, 8) & vFF)) * vM;
                        v = (v ^ (Vector256.ShiftRightLogical(c, 16) & vFF)) * vM;
                        v = (v ^ Vector256.ShiftRightLogical(c, 24)) * vM;

                        var src = Vector256.LoadUnsafe(ref wordRef, (nuint)blockIdx);
                        (src ^ v).StoreUnsafe(ref wordRef, (nuint)blockIdx);
                        c += vStep;
                    }
                }

                for (; blockIdx < numBlocks; blockIdx++)
                {
                    words[blockIdx] ^= GenerateKey(unchecked(baseCounter + (uint)blockIdx));
                }
            }
            else
            {
                for (int blockIdx = 0; blockIdx < numBlocks; blockIdx++)
                {
                    int off = blockIdx << 2;
                    uint val = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(off, 4));
                    val ^= GenerateKey(unchecked(baseCounter + (uint)blockIdx));
                    BinaryPrimitives.WriteUInt32LittleEndian(body.Slice(off, 4), val);
                }
            }

            pos += alignedSize;
        }

        // Tail: remaining bytes
        if (pos < data.Length)
        {
            uint key = GenerateKey(unchecked(baseCounter + (uint)numBlocks));
            Span<byte> keyBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(keyBytes, key);
            int bytesRemaining = data.Length - pos;
            for (int i = 0; i < bytesRemaining; i++)
                data[pos + i] ^= keyBytes[i];
        }
    }

    /// <summary>
    /// Parses the PCK header into structured content (languages + file entries).
    /// </summary>
    public async ValueTask<PckContent> ParseAsync(CancellationToken cancellationToken = default)
    {
        byte[] header = await ReadDecryptedHeaderAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        return ParseHeaderSpan(header);
    }

    private PckContent ParseHeaderSpan(ReadOnlySpan<byte> header)
    {
        int pos = 0;
        uint flag = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(pos, 4));
        pos += 4;
        bool bigEndian = flag == 0x01000000;
        if (bigEndian)
            throw new NotSupportedException("Big-endian PCK files are not supported");

        uint languagesSectorSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(pos, 4));
        pos += 4;
        uint banksSectorSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(pos, 4));
        pos += 4;
        uint soundsSectorSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(pos, 4));
        pos += 4;

        uint externalsSectorSize = 0;
        const uint overhead = 16u;
        if (languagesSectorSize + banksSectorSize + soundsSectorSize + overhead < (uint)header.Length)
        {
            externalsSectorSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(pos, 4));
            pos += 4;
        }

        var languages = ParseLanguagesSpan(header.Slice(pos, (int)languagesSectorSize));
        pos += (int)languagesSectorSize;

        var entries = new Dictionary<ulong, PckFileEntry>();
        ParseSectorSpan(header.Slice(pos, (int)banksSectorSize), PckSectorType.Bank, entries);
        pos += (int)banksSectorSize;
        ParseSectorSpan(header.Slice(pos, (int)soundsSectorSize), PckSectorType.Sound, entries);
        pos += (int)soundsSectorSize;
        if (externalsSectorSize > 0)
        {
            ParseSectorSpan(header.Slice(pos, (int)externalsSectorSize), PckSectorType.External, entries);
        }

        return new PckContent(languages, entries, _isVfsEncrypted);
    }

    /// <summary>
    /// Reads and (if VFS-encrypted) decrypts the raw file data for a given entry.
    /// </summary>
    public byte[] GetFileData(PckFileEntry entry)
    {
        _file.Seek(entry.Offset, SeekOrigin.Begin);
        byte[] data = GC.AllocateUninitializedArray<byte>((int)entry.Size);
        _file.ReadExactly(data);

        if (_isVfsEncrypted)
            DecipherInplace(data, (uint)entry.FileId, 0);

        return data;
    }

    /// <summary>
    /// Asynchronously reads and (if VFS-encrypted) decrypts the raw file data for a given entry.
    /// </summary>
    public async ValueTask<byte[]> GetFileDataAsync(
        PckFileEntry entry,
        CancellationToken cancellationToken = default
    )
    {
        _file.Seek(entry.Offset, SeekOrigin.Begin);
        byte[] data = GC.AllocateUninitializedArray<byte>((int)entry.Size);
        await _file.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);

        if (_isVfsEncrypted)
            DecipherInplace(data, (uint)entry.FileId, 0);

        return data;
    }

    // ── private helpers ──────────────────────────────────────────────

    private async ValueTask<byte[]> ReadDecryptedHeaderAsync(
        bool autoReset = false,
        CancellationToken cancellationToken = default
    )
    {
        if (autoReset)
            _file.Seek(0, SeekOrigin.Begin);

        byte[] prefix = new byte[8];
        await _file.ReadExactlyAsync(prefix, cancellationToken).ConfigureAwait(false);
        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(0, 4));
        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(4, 4));

        if (headerSize < 16)
            throw new InvalidDataException($"Header size too small: {headerSize}");

        byte[] headerContent = GC.AllocateUninitializedArray<byte>((int)headerSize);
        await _file.ReadExactlyAsync(headerContent, cancellationToken).ConfigureAwait(false);

        if (magic == AKPK_MAGIC)
        {
            _isVfsEncrypted = false;
            return headerContent;
        }

        // VFS encrypted: decrypt payload in-place after the 4-byte flag and set LE flag = 1
        _isVfsEncrypted = true;
        DecipherInplace(headerContent.AsSpan(4), headerSize, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(headerContent.AsSpan(0, 4), 1);
        return headerContent;
    }

    private static Dictionary<uint, PckLanguage> ParseLanguagesSpan(ReadOnlySpan<byte> sector)
    {
        if (sector.IsEmpty)
            return new Dictionary<uint, PckLanguage>();

        uint count = BinaryPrimitives.ReadUInt32LittleEndian(sector[..4]);
        var languages = new Dictionary<uint, PckLanguage>((int)count);

        int pos = 4;
        for (int i = 0; i < count; i++)
        {
            uint nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos, 4));
            uint langId = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos + 4, 4));
            pos += 8;

            int off = (int)nameOffset;
            byte b1 = sector[off];
            byte b2 = sector[off + 1];

            string name;
            if (b1 == 0 || b2 == 0)
            {
                int len = Math.Min(0x20, sector.Length - off);
                name = Encoding.Unicode.GetString(sector.Slice(off, len));
            }
            else
            {
                int len = Math.Min(0x10, sector.Length - off);
                name = Encoding.UTF8.GetString(sector.Slice(off, len));
            }

            int nullIdx = name.IndexOf('\0');
            if (nullIdx >= 0)
                name = name[..nullIdx];

            languages[langId] = new PckLanguage(langId, name);
        }

        return languages;
    }

    private static void ParseSectorSpan(
        ReadOnlySpan<byte> sector,
        PckSectorType sectorType,
        Dictionary<ulong, PckFileEntry> entries
    )
    {
        if (sector.IsEmpty)
            return;

        uint fileCount = BinaryPrimitives.ReadUInt32LittleEndian(sector[..4]);
        if (fileCount == 0)
            return;

        entries.EnsureCapacity(entries.Count + (int)fileCount);
        uint entrySize = ((uint)sector.Length - 4) / fileCount;
        bool altMode = entrySize >= 0x18;

        int pos = 4;
        for (int i = 0; i < fileCount; i++)
        {
            ulong fileId;
            if (altMode && sectorType == PckSectorType.External)
            {
                uint idLow = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos, 4));
                uint idHigh = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos + 4, 4));
                pos += 8;
                fileId = idLow | ((ulong)idHigh << 32);
            }
            else
            {
                fileId = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos, 4));
                pos += 4;
            }

            uint blockSize = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos, 4));
            pos += 4;

            uint size;
            if (altMode && sectorType != PckSectorType.External)
            {
                size = (uint)BinaryPrimitives.ReadInt64LittleEndian(sector.Slice(pos, 8));
                pos += 8;
            }
            else
            {
                size = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos, 4));
                pos += 4;
            }

            uint rawOffset = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos, 4));
            uint languageId = BinaryPrimitives.ReadUInt32LittleEndian(sector.Slice(pos + 4, 4));
            pos += 8;

            long offset = blockSize != 0 ? (long)rawOffset * blockSize : rawOffset;
            entries[fileId] = new PckFileEntry(fileId, size, offset, languageId, sectorType);
        }
    }

    public static List<PckLanguage> ParseLanguages(BinaryReader reader, uint sectorSize)
    {
        if (sectorSize == 0)
            return [];

        long sectorStart = reader.BaseStream.Position;
        uint count = reader.ReadUInt32();
        var languages = new List<PckLanguage>((int)count);
        Span<byte> utf16Buf = stackalloc byte[0x20];
        Span<byte> utf8Buf = stackalloc byte[0x10];

        for (int i = 0; i < count; i++)
        {
            uint nameOffset = reader.ReadUInt32();
            uint langId = reader.ReadUInt32();

            long savedPos = reader.BaseStream.Position;
            reader.BaseStream.Position = sectorStart + nameOffset;

            byte b1 = reader.ReadByte();
            byte b2 = reader.ReadByte();
            reader.BaseStream.Position = sectorStart + nameOffset;

            string name;
            if (b1 == 0 || b2 == 0)
            {
                int read = reader.BaseStream.Read(utf16Buf);
                name = Encoding.Unicode.GetString(utf16Buf[..read]);
            }
            else
            {
                int read = reader.BaseStream.Read(utf8Buf);
                name = Encoding.UTF8.GetString(utf8Buf[..read]);
            }
            int nullIdx = name.IndexOf('\0');
            if (nullIdx >= 0)
                name = name[..nullIdx];

            languages.Add(new PckLanguage(langId, name));
            reader.BaseStream.Position = savedPos;
        }

        reader.BaseStream.Position = sectorStart + sectorSize;
        return languages;
    }

    /// <summary>
    /// Parses one file-entry sector (banks, sounds, or externals).
    /// Entry size is auto-detected: 20 bytes (normal) or 24 bytes (alt mode).
    /// </summary>
    public static IEnumerable<PckFileEntry> ParseSector(
        BinaryReader reader,
        uint sectorSize,
        PckSectorType sectorType
    )
    {
        if (sectorSize == 0)
            yield break;

        long sectorStart = reader.BaseStream.Position;
        uint fileCount = reader.ReadUInt32();
        if (fileCount == 0)
        {
            reader.BaseStream.Position = sectorStart + sectorSize;
            yield break;
        }

        uint entrySize = (sectorSize - 4) / fileCount;
        bool altMode = entrySize >= 0x18;

        for (int i = 0; i < fileCount; i++)
        {
            ulong fileId;
            if (altMode && sectorType == PckSectorType.External)
            {
                uint idLow = reader.ReadUInt32();
                uint idHigh = reader.ReadUInt32();
                fileId = idLow | ((ulong)idHigh << 32);
            }
            else
            {
                fileId = reader.ReadUInt32();
            }

            uint blockSize = reader.ReadUInt32();

            uint size;
            if (altMode && sectorType != PckSectorType.External)
            {
                size = (uint)reader.ReadInt64();
            }
            else
            {
                size = reader.ReadUInt32();
            }

            uint rawOffset = reader.ReadUInt32();
            uint languageId = reader.ReadUInt32();

            long offset = blockSize != 0 ? (long)rawOffset * blockSize : rawOffset;
            yield return new PckFileEntry(fileId, size, offset, languageId, sectorType);
        }

        reader.BaseStream.Position = sectorStart + sectorSize;
    }
}
