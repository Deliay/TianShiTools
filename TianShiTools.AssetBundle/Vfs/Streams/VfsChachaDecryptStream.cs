using BydTools.Utils.Crypto;
using BydTools.VFS;

namespace TianShiTools.AssetBundle.Vfs.Streams;

public class VfsChachaDecryptStream : Stream
{
    private readonly FVFBlockFileInfo _file;
    private readonly Stream _chkStream;
    private readonly long _baseOffset;
    private readonly CSChaCha20 _chaCha20;
    private readonly byte[] _keystreamBlock = new byte[CSChaCha20.processBytesAtTime];
    private int _keystreamOffset = CSChaCha20.processBytesAtTime;
    private long _position;

    public VfsChachaDecryptStream(VfsBlock block, in FVFBlockFileInfo file, byte[]? key = null)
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

        Span<byte> nonce = stackalloc byte[VFSDefine.BLOCK_HEAD_LEN];
        VfsReader.WriteNonce(nonce, block.Info.version, file.ivSeed);
        _chaCha20 = new CSChaCha20((key ?? VFSDefine.DefaultChaChaKey).AsSpan(), nonce, 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _chkStream.Dispose();
            _chaCha20.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await _chkStream.DisposeAsync().ConfigureAwait(false);
        _chaCha20.Dispose();
        await base.DisposeAsync().ConfigureAwait(false);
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
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (realOffset < 0 || realOffset > Length)
            throw new ArgumentOutOfRangeException(nameof(offset));

        if (realOffset == _position)
            return _position;

        _chkStream.Seek(_baseOffset + realOffset, SeekOrigin.Begin);
        _position = realOffset;

        var blockIndex = (uint)(realOffset >> 6);
        var byteInBlock = (int)(realOffset & 63);
        _chaCha20.SetCounter(1u + blockIndex);
        if (byteInBlock == 0)
        {
            _keystreamOffset = CSChaCha20.processBytesAtTime;
        }
        else
        {
            _chaCha20.GenerateKeystreamBlock(_keystreamBlock);
            _keystreamOffset = byteInBlock;
        }

        return _position;
    }

    public override void SetLength(long value)
    {
        throw new NotImplementedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotImplementedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var remaining = Length - _position;
        if (remaining <= 0 || buffer.IsEmpty)
            return 0;

        var safeCount = (int)Math.Min(remaining, buffer.Length);
        var read = _chkStream.Read(buffer[..safeCount]);
        if (read > 0)
        {
            DecryptSpanInPlace(buffer[..read]);
            _position += read;
        }

        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var remaining = Length - _position;
        if (remaining <= 0 || buffer.IsEmpty)
            return 0;

        var safeCount = (int)Math.Min(remaining, buffer.Length);
        var read = await _chkStream.ReadAsync(buffer[..safeCount], cancellationToken).ConfigureAwait(false);
        if (read > 0)
        {
            DecryptSpanInPlace(buffer.Span[..read]);
            _position += read;
        }

        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    private void DecryptSpanInPlace(Span<byte> buffer)
    {
        // 1. Drain any remaining bytes from the buffered 64-byte keystream block
        var bufferedRemaining = CSChaCha20.processBytesAtTime - _keystreamOffset;
        if (bufferedRemaining > 0)
        {
            var toUse = Math.Min(buffer.Length, bufferedRemaining);
            var ks = _keystreamBlock.AsSpan(_keystreamOffset, toUse);
            for (var i = 0; i < toUse; i++)
            {
                buffer[i] ^= ks[i];
            }

            _keystreamOffset += toUse;
            buffer = buffer[toUse..];
            if (buffer.IsEmpty)
                return;
        }

        // 2. Transform full 64-byte blocks directly in-place with SIMD
        var fullLen = buffer.Length & ~63;
        if (fullLen > 0)
        {
            _chaCha20.TransformInPlace(buffer[..fullLen]);
            buffer = buffer[fullLen..];
            if (buffer.IsEmpty)
                return;
        }

        // 3. Generate one 64-byte keystream block for the remaining 1..63 tail bytes
        _chaCha20.GenerateKeystreamBlock(_keystreamBlock);
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] ^= _keystreamBlock[i];
        }

        _keystreamOffset = buffer.Length;
    }

    public override bool CanRead => _chkStream.CanRead;
    public override bool CanSeek => _chkStream.CanSeek;
    public override bool CanWrite => false;
    public override long Length => _file.len;
    public override long Position
    {
        get => _position;
        set => Seek(value, SeekOrigin.Begin);
    }
}
