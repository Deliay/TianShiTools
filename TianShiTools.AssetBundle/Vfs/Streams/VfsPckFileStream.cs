using BydTools.VFS.Pck;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class VfsPckFileStream : Stream
{
    private readonly Stream _underlyingStream;
    private readonly PckFileEntry _pckFileEntry;
    private readonly bool _decrypt;

    public VfsPckFileStream(Stream underlyingStream, PckFileEntry pckFileEntry, bool decrypt)
    {
        _underlyingStream = underlyingStream;
        _pckFileEntry = pckFileEntry;
        _decrypt = decrypt;
        _underlyingStream.Seek(pckFileEntry.Offset, SeekOrigin.Begin);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _underlyingStream.Dispose();
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await _underlyingStream.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    public override void Flush()
    {
        throw new NotImplementedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var remaining = Length - Position;
        if (remaining <= 0 || buffer.IsEmpty)
            return 0;

        var safeCount = (int)Math.Min(remaining, buffer.Length);
        var pos = Position;
        var bytesRead = _underlyingStream.Read(buffer[..safeCount]);
        if (bytesRead > 0 && _decrypt)
            PckParser.DecipherInplace(buffer[..bytesRead], (uint)_pckFileEntry.FileId, (int)pos);
        return bytesRead;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var remaining = Length - Position;
        if (remaining <= 0 || buffer.IsEmpty)
            return 0;

        var safeCount = (int)Math.Min(remaining, buffer.Length);
        var pos = Position;
        var bytesRead = await _underlyingStream.ReadAsync(buffer[..safeCount], cancellationToken).ConfigureAwait(false);
        if (bytesRead > 0 && _decrypt)
            PckParser.DecipherInplace(buffer.Span[..bytesRead], (uint)_pckFileEntry.FileId, (int)pos);
        return bytesRead;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override long Seek(long offset, SeekOrigin origin)
    {
        var realOffset = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (realOffset < 0 || realOffset > Length)
            throw new ArgumentOutOfRangeException(nameof(offset));

        if (realOffset == Position) return Position;

        _underlyingStream.Seek(_pckFileEntry.Offset + realOffset, SeekOrigin.Begin);
        return realOffset;
    }

    public override void SetLength(long value)
    {
        throw new NotImplementedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotImplementedException();
    }

    public override bool CanRead => _underlyingStream.CanRead;
    public override bool CanSeek => _underlyingStream.CanSeek;
    public override bool CanWrite => false;
    public override long Length => _pckFileEntry.Size;
    public override long Position
    {
        get => _underlyingStream.Position - _pckFileEntry.Offset;
        set => _underlyingStream.Position = _pckFileEntry.Offset + value;
    }
}
