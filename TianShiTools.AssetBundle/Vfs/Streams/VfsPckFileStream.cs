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
        _underlyingStream.Dispose();
        base.Dispose(disposing);
    }

    public override void Flush()
    {
        throw new NotImplementedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var safeCount = Math.Min((int)(Length - Position), count);
        long pos = Position;
        int bytesRead = _underlyingStream.Read(buffer, offset, safeCount);
        if (bytesRead > 0 && _decrypt)
            PckParser.DecipherInplace(buffer.AsSpan(offset, bytesRead), (uint)_pckFileEntry.FileId, (int)pos);
        return bytesRead;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        var realOffset = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (realOffset < 0 || realOffset > Length || realOffset > Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        
        if (realOffset == Position) return Position;
        
        return _underlyingStream.Seek(_pckFileEntry.Offset + realOffset, SeekOrigin.Begin);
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