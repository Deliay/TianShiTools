using BydTools.VFS;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class VfsFilePassthroughStream : Stream
{
    private readonly FVFBlockFileInfo _file;
    private readonly Stream _chkStream;

    public VfsFilePassthroughStream(VfsBlock block, in FVFBlockFileInfo file)
    {
        _file = file;
        _chkStream = block.OpenFileSystemReadStream(in file);
        _chkStream.Seek(file.offset, SeekOrigin.Begin);
    }

    protected override void Dispose(bool disposing)
    {
        _chkStream.Dispose();
        base.Dispose(disposing);
    }

    public override void Flush()
    {
        throw new NotImplementedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var safeCount = Math.Min((int)(Length - Position), count);
        return _chkStream.Read(buffer, offset, safeCount);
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
        
        return _chkStream.Seek(_file.offset + realOffset, SeekOrigin.Begin);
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
        get => _chkStream.Position - _file.offset; 
        set => _chkStream.Position = value + _file.offset; 
    }
}