using System.Buffers;
using BydTools.Utils.Crypto;
using BydTools.VFS;

namespace TianShiTools.Database.Api.Endfield.Resources.Streams;

public class VfsChachaDecryptStream : Stream
{
    private readonly FVFBlockFileInfo _file;
    private readonly Stream _chkStream;
    private readonly CSChaCha20 _chaCha20;
    
    public VfsChachaDecryptStream(string path, in FVFBlockFileInfo file, int version, byte[]? key = null)
    {
        _file = file;
        _chkStream = file.OpenChkStream(path);
        _chkStream.Seek(file.offset, SeekOrigin.Begin);
        var nonce = file.GetNonce(version);
        _chaCha20 = new CSChaCha20(key ?? VFSDefine.DefaultChaChaKey, nonce, 1);
    }

    protected override void Dispose(bool disposing)
    {
        _chkStream.Dispose();
        _chaCha20.Dispose();
        base.Dispose(disposing);
    }

    public override void Flush()
    {
        throw new NotImplementedException();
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

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_chkStream.Position - _file.offset >= _file.len) return 0;
        var workBuffer = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            var read = _chkStream.Read(workBuffer, 0, count);
            var decryptBytes = _chaCha20.DecryptBytes(workBuffer);
            Buffer.BlockCopy(decryptBytes, 0, buffer, offset, read);
            return read;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(workBuffer);
        }
    }


    public override bool CanRead => _chkStream.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => _file.len;
    public override long Position 
    { 
        get => _chkStream.Position - _file.offset; 
        set => throw new NotImplementedException(); 
    }
}