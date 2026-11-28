using System.Buffers;
using BydTools.Utils.Crypto;
using BydTools.VFS;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class VfsChachaDecryptStream : Stream
{
    private readonly FVFBlockFileInfo _file;
    private readonly Stream _chkStream;
    private readonly CSChaCha20 _chaCha20;
    
    public VfsChachaDecryptStream(VfsBlock block, in FVFBlockFileInfo file, byte[]? key = null)
    {
        _file = file;
        _chkStream = block.OpenFileSystemReadStream(in file);
        _chkStream.Seek(file.offset, SeekOrigin.Begin);
        var nonce = file.GetNonce(block.Info.version);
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
        var realOffset = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (realOffset < 0 || realOffset > Length)
            throw new ArgumentOutOfRangeException(nameof(offset));

        if (realOffset < Position) throw new NotImplementedException();
        
        if (realOffset > Length) throw new ArgumentOutOfRangeException(nameof(offset));
        
        if (realOffset == Position) return Position;
        
        var bytesSeek = realOffset - Position;

        var remainder = (int)(bytesSeek % 1024);
        var rounds = bytesSeek / 1024;

        var buffer = ArrayPool<byte>.Shared.Rent(1024);
        try
        {
            for (var i = 0; i < rounds; i++)
            {
                ReadExactly(buffer, 0, 1024);
            }
            ReadExactly(buffer, 0, remainder);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return Position;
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
        var safeCount = Math.Min((int)(Length - Position), count);
        var workBuffer = ArrayPool<byte>.Shared.Rent(safeCount);
        try
        {
            var read = _chkStream.Read(workBuffer, 0, safeCount);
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