using BydTools.VFS.Pck;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class XorDecryptStream(Stream underlyingStream, uint seed, int startOffset = 0) : Stream
{
    public override async ValueTask DisposeAsync()
    {
        await underlyingStream.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            underlyingStream.Dispose();
        base.Dispose(disposing);
    }

    public override void Flush() => underlyingStream.Flush();

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
            return 0;

        var pos = Position;
        var bytesRead = underlyingStream.Read(buffer);
        if (bytesRead > 0)
            PckParser.DecipherInplace(buffer[..bytesRead], seed, (int)pos);
        return bytesRead;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty)
            return 0;

        var pos = Position;
        var bytesRead = await underlyingStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (bytesRead > 0)
            PckParser.DecipherInplace(buffer.Span[..bytesRead], seed, (int)pos);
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
        if (realOffset > Length || realOffset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        underlyingStream.Seek(realOffset + startOffset, SeekOrigin.Begin);
        return realOffset;
    }

    public override void SetLength(long value) => underlyingStream.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count) => underlyingStream.Write(buffer, offset, count);

    public override bool CanRead => underlyingStream.CanRead;
    public override bool CanSeek => underlyingStream.CanSeek;
    public override bool CanWrite => underlyingStream.CanWrite;
    public override long Length => underlyingStream.Length - startOffset;
    public override long Position { get => underlyingStream.Position - startOffset; set => underlyingStream.Position = value + startOffset; }
}
