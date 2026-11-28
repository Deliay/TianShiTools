using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using BydTools.VFS.Pck;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class VfsPckReader : IDisposable, IAsyncDisposable
{
    private readonly Stream _underlyingStream;
    private readonly bool _encrypted;
    private readonly BinaryReader _reader;
    private readonly uint _headerSize;

    public bool Encrypted => _encrypted;

    public VfsPckReader(Stream underlyingStream)
    {
        underlyingStream.Seek(0, SeekOrigin.Begin);
        Span<byte> header = stackalloc byte[12];
        underlyingStream.ReadExactly(header);
        var magic = BinaryPrimitives.ReadUInt32LittleEndian(header[..4]);
        _headerSize = BinaryPrimitives.ReadUInt32LittleEndian(header[4..8]);
        _encrypted = magic != PckParser.AKPK_MAGIC;
        _underlyingStream = _encrypted
            ? new XorDecryptStream(underlyingStream, _headerSize, (int)underlyingStream.Position)
            : underlyingStream;
        _reader = new BinaryReader(_underlyingStream, Encoding.UTF8, leaveOpen: true);
    }

    private VfsPckReader(Stream underlyingStream, uint headerSize, bool encrypted)
    {
        _headerSize = headerSize;
        _encrypted = encrypted;
        _underlyingStream = encrypted
            ? new XorDecryptStream(underlyingStream, headerSize, (int)underlyingStream.Position)
            : underlyingStream;
        _reader = new BinaryReader(_underlyingStream, Encoding.UTF8, leaveOpen: true);
    }

    public static async Task<VfsPckReader> CreateAsync(Stream underlyingStream, CancellationToken cancellationToken = default)
    {
        underlyingStream.Seek(0, SeekOrigin.Begin);
        var header = ArrayPool<byte>.Shared.Rent(12);
        try
        {
            await underlyingStream.ReadExactlyAsync(header.AsMemory(0, 12), cancellationToken).ConfigureAwait(false);
            var magic = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0, 4));
            var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4, 4));
            var encrypted = magic != PckParser.AKPK_MAGIC;
            return new VfsPckReader(underlyingStream, headerSize, encrypted);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(header);
        }
    }

    private PckContent ReadPckContentFromReader(BinaryReader reader)
    {
        var languagesSectorSize = reader.ReadUInt32();
        var banksSectorSize = reader.ReadUInt32();
        var soundsSectorSize = reader.ReadUInt32();

        var externalsSectorSize = 0u;
        const uint overhead = 16u; // flag + 3 sector-size fields
        if (languagesSectorSize + banksSectorSize + soundsSectorSize + overhead < _headerSize)
            externalsSectorSize = reader.ReadUInt32();

        var languagesList = PckParser.ParseLanguages(reader, languagesSectorSize);
        var languages = new Dictionary<uint, PckLanguage>(languagesList.Count);
        foreach (var lang in languagesList)
            languages[lang.Id] = lang;

        var entries = new Dictionary<ulong, PckFileEntry>();
        foreach (var e in PckParser.ParseSector(reader, banksSectorSize, PckSectorType.Bank))
            entries[e.FileId] = e;
        foreach (var e in PckParser.ParseSector(reader, soundsSectorSize, PckSectorType.Sound))
            entries[e.FileId] = e;
        if (externalsSectorSize > 0)
        {
            foreach (var e in PckParser.ParseSector(reader, externalsSectorSize, PckSectorType.External))
                entries[e.FileId] = e;
        }

        return new PckContent(languages, entries, _encrypted);
    }

    public async Task<PckContent> ReadPckContentAsync(CancellationToken cancellationToken = default)
    {
        // Header payload after the 4-byte flag field has size (_headerSize - 4)
        var payloadSize = (int)Math.Max(0, (long)_headerSize - 4);
        if (payloadSize == 0)
            return ReadPckContentFromReader(_reader);

        var rented = ArrayPool<byte>.Shared.Rent(payloadSize);
        try
        {
            await _underlyingStream.ReadExactlyAsync(rented.AsMemory(0, payloadSize), cancellationToken).ConfigureAwait(false);
            using var ms = new MemoryStream(rented, 0, payloadSize, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
            return ReadPckContentFromReader(br);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public IEnumerable<PckContent> ReadPckContents()
    {
        yield return ReadPckContentFromReader(_reader);
    }

    public void Dispose()
    {
        _reader.Dispose();
        _underlyingStream.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        _reader.Dispose();
        await _underlyingStream.DisposeAsync().ConfigureAwait(false);
    }
}
