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
        return _chkStream.Read(buffer, offset, count);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotImplementedException();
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
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => _file.len;
    public override long Position 
    { 
        get => _chkStream.Position - _file.offset; 
        set => _chkStream.Position = value + _file.offset; 
    }
}