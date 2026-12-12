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

    private static PckContent ReadPckContentFromReader(BinaryReader reader, uint headerSize, bool encrypted)
    {
        var languagesSectorSize = reader.ReadUInt32();
        var banksSectorSize = reader.ReadUInt32();
        var soundsSectorSize = reader.ReadUInt32();

        var externalsSectorSize = 0u;
        const uint overhead = 16u; // flag + 3 sector-size fields
        if (languagesSectorSize + banksSectorSize + soundsSectorSize + overhead < headerSize)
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

        return new PckContent(languages, entries, encrypted);
    }

    public const int DefaultInitialPrefetchBytes = 262144;

    /// <summary>
    /// Parses a PCK header from <paramref name="underlyingStream"/> using a single prefetched read
    /// (default 256 KiB) to minimize round-trips over remote/HTTP Range streams.
    /// Falls back to one additional read only when the PCK header exceeds <paramref name="initialPrefetchBytes"/>.
    /// </summary>
    public static async Task<PckContent> ReadPckContentAsync(
        Stream underlyingStream,
        int initialPrefetchBytes = DefaultInitialPrefetchBytes,
        CancellationToken cancellationToken = default)
    {
        var prefetchSize = Math.Max(12, initialPrefetchBytes);
        if (underlyingStream.CanSeek)
        {
            underlyingStream.Seek(0, SeekOrigin.Begin);
            if (underlyingStream.Length < 12)
                throw new EndOfStreamException("PCK stream is shorter than the 12-byte header prefix.");

            prefetchSize = (int)Math.Min(underlyingStream.Length, prefetchSize);
        }

        var buffer = ArrayPool<byte>.Shared.Rent(prefetchSize);
        try
        {
            int bytesRead;
            if (underlyingStream.CanSeek)
            {
                await underlyingStream.ReadExactlyAsync(buffer.AsMemory(0, prefetchSize), cancellationToken)
                    .ConfigureAwait(false);
                bytesRead = prefetchSize;
            }
            else
            {
                bytesRead = await underlyingStream.ReadAtLeastAsync(
                        buffer.AsMemory(0, prefetchSize),
                        minimumBytes: 12,
                        throwOnEndOfStream: true,
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            var magic = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4));
            var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(4, 4));
            var encrypted = magic != PckParser.AKPK_MAGIC;
            var payloadSize = (int)Math.Max(0, (long)headerSize - 4);
            var totalNeeded = 12 + payloadSize;

            if (bytesRead < totalNeeded)
            {
                var larger = ArrayPool<byte>.Shared.Rent(totalNeeded);
                buffer.AsSpan(0, bytesRead).CopyTo(larger);
                ArrayPool<byte>.Shared.Return(buffer);
                buffer = larger;

                await underlyingStream.ReadExactlyAsync(
                        buffer.AsMemory(bytesRead, totalNeeded - bytesRead),
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            if (encrypted && payloadSize > 0)
            {
                PckParser.DecipherInplace(buffer.AsSpan(12, payloadSize), headerSize, 0);
            }

            using var ms = new MemoryStream(buffer, 12, payloadSize, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
            return ReadPckContentFromReader(br, headerSize, encrypted);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public async Task<PckContent> ReadPckContentAsync(CancellationToken cancellationToken = default)
    {
        // Header payload after the 4-byte flag field has size (_headerSize - 4)
        var payloadSize = (int)Math.Max(0, (long)_headerSize - 4);
        if (payloadSize == 0)
            return ReadPckContentFromReader(_reader, _headerSize, _encrypted);

        var rented = ArrayPool<byte>.Shared.Rent(payloadSize);
        try
        {
            await _underlyingStream.ReadExactlyAsync(rented.AsMemory(0, payloadSize), cancellationToken).ConfigureAwait(false);
            using var ms = new MemoryStream(rented, 0, payloadSize, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
            return ReadPckContentFromReader(br, _headerSize, _encrypted);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public IEnumerable<PckContent> ReadPckContents()
    {
        yield return ReadPckContentFromReader(_reader, _headerSize, _encrypted);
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
