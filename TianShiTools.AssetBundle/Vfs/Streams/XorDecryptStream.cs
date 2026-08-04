using BydTools.VFS.Pck;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class XorDecryptStream(Stream underlyingStream, uint seed, int startOffset = 0) : Stream
{
    public override async ValueTask DisposeAsync()
    {
        await underlyingStream.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void Dispose(bool disposing)
    {
        underlyingStream.Dispose();
        base.Dispose(disposing);
    }

    public override void Flush() => underlyingStream.Flush();

    public override int Read(byte[] buffer, int offset, int count)
    {
        var pos = Position;
        var bytesRead = underlyingStream.Read(buffer, offset, count);
        PckParser.DecipherInplace(buffer.AsSpan(offset, bytesRead), seed, (int)pos);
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
        if (realOffset > Length || realOffset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        return underlyingStream.Seek(realOffset + startOffset, origin);
    }

    public override void SetLength(long value) => underlyingStream.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count) => underlyingStream.Write(buffer, offset, count);

    public override bool CanRead => underlyingStream.CanRead;
    public override bool CanSeek => underlyingStream.CanSeek;
    public override bool CanWrite => underlyingStream.CanWrite;
    public override long Length => underlyingStream.Length - startOffset;
    public override long Position { get => underlyingStream.Position - startOffset; set => underlyingStream.Position = value + startOffset; }
}