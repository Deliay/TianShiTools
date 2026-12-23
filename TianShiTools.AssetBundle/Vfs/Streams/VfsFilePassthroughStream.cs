using BydTools.VFS;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class VfsFilePassthroughStream : Stream
{
    private readonly FVFBlockFileInfo _file;
    private readonly Stream _chkStream;
    private readonly long _baseOffset;

    public VfsFilePassthroughStream(VfsBlock block, in FVFBlockFileInfo file)
    {
        _file = file;
        var slice = block.TryOpenFileSystemSliceStream(in file);
        if (slice is not null)
        {
            _chkStream = slice;
            _baseOffset = 0;
        }
        else
        {
            _chkStream = block.OpenFileSystemReadStream(in file);
            _baseOffset = file.offset;
            _chkStream.Seek(_baseOffset, SeekOrigin.Begin);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _chkStream.Dispose();
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await _chkStream.DisposeAsync().ConfigureAwait(false);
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
        return _chkStream.Read(buffer[..safeCount]);
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var remaining = Length - Position;
        if (remaining <= 0 || buffer.IsEmpty)
            return ValueTask.FromResult(0);

        var safeCount = (int)Math.Min(remaining, buffer.Length);
        return _chkStream.ReadAsync(buffer[..safeCount], cancellationToken);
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

        _chkStream.Seek(_baseOffset + realOffset, SeekOrigin.Begin);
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

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => _file.len;
    public override long Position
    {
        get => _chkStream.Position - _baseOffset;
        set => _chkStream.Position = value + _baseOffset;
    }
}
