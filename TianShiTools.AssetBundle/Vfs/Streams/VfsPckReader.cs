using System.Buffers.Binary;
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
        _underlyingStream = underlyingStream;
        _underlyingStream.Seek(0, SeekOrigin.Begin);
        var buffer = new byte[4];
        _underlyingStream.ReadExactly(buffer);
        var magic = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        _underlyingStream.ReadExactly(buffer);
        _headerSize = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        _encrypted = magic != PckParser.AKPK_MAGIC;
        _underlyingStream.ReadExactly(buffer);
        var flag = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        _underlyingStream = _encrypted ? new XorDecryptStream(underlyingStream, _headerSize, (int)underlyingStream.Position) : underlyingStream;
        _reader = new BinaryReader(_underlyingStream);
    }

    private PckContent ReadPckContent()
    {
        var languagesSectorSize = _reader.ReadUInt32();
        var banksSectorSize = _reader.ReadUInt32();
        var soundsSectorSize = _reader.ReadUInt32();
        
        var externalsSectorSize = 0u;
        const uint overhead = 16u; // flag + 3 sector-size fields
        if (languagesSectorSize + banksSectorSize + soundsSectorSize + overhead < _headerSize)
            externalsSectorSize = _reader.ReadUInt32();
        
        
        var languages = PckParser.ParseLanguages(_reader, languagesSectorSize).ToDictionary(l => l.Id);

        var entries = PckParser.ParseSector(_reader, banksSectorSize, PckSectorType.Bank)
            .Concat(PckParser.ParseSector(_reader, soundsSectorSize, PckSectorType.Sound))
            .Concat(externalsSectorSize > 0 ? PckParser.ParseSector(_reader, externalsSectorSize, PckSectorType.External) : [])
            .ToDictionary(e => e.FileId);

        return new PckContent(languages, entries, _encrypted);
    }

    public IEnumerable<PckContent> ReadPckContents()
    {
        yield return ReadPckContent();
    }
    
    public void Dispose()
    {
        _reader.Dispose();
        _underlyingStream.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await _underlyingStream.DisposeAsync();
    }
}