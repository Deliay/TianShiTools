using System.Buffers;
using System.Buffers.Binary;

namespace BydTools.VFS.CriUsm;

/// <summary>
/// Forward-only streaming demultiplexer that reads a CRI USM (Sofdec2) container
/// and exposes only the elementary video payload bytes (<c>@SFV</c> chunks with <c>dataType == 0</c>)
/// with O(1) memory overhead.
/// </summary>
public sealed class UsmVideoStream : Stream
{
    private const uint CRID_SIG_BE = 0x43524944; // "CRID"
    private const uint SFV_SIG_BE = 0x40534656;  // "@SFV"
    private const uint SFA_SIG_BE = 0x40534641;  // "@SFA"
    private const uint SBT_SIG_BE = 0x40534254;  // "@SBT"
    private const uint CUE_SIG_BE = 0x40435545;  // "@CUE"
    private const uint ALP_SIG_BE = 0x40414C50;  // "@ALP"
    private const int ChunkHeaderPrefixSize = 16;

    private readonly Stream _source;
    private readonly bool _leaveOpen;
    private readonly byte[] _headerBuf = new byte[ChunkHeaderPrefixSize];

    private int _payloadRemaining;
    private int _paddingToSkip;
    private bool _eof;
    private long _position;
    private bool _disposed;

    public UsmVideoStream(Stream source, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _leaveOpen = leaveOpen;
    }

    public override bool CanRead => !_disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => _position;
        set => throw new NotSupportedException();
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsEmpty || _eof)
            return 0;

        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            if (_payloadRemaining == 0)
            {
                if (!AdvanceToNextVideoPayload())
                    break;
            }

            int toRead = Math.Min(buffer.Length - totalRead, _payloadRemaining);
            int read = _source.Read(buffer.Slice(totalRead, toRead));
            if (read == 0)
            {
                _eof = true;
                break;
            }

            _payloadRemaining -= read;
            totalRead += read;
            _position += read;
        }

        return totalRead;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsEmpty || _eof)
            return 0;

        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            if (_payloadRemaining == 0)
            {
                if (!await AdvanceToNextVideoPayloadAsync(cancellationToken).ConfigureAwait(false))
                    break;
            }

            int toRead = Math.Min(buffer.Length - totalRead, _payloadRemaining);
            int read = await _source.ReadAsync(buffer.Slice(totalRead, toRead), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                _eof = true;
                break;
            }

            _payloadRemaining -= read;
            totalRead += read;
            _position += read;
        }

        return totalRead;
    }

    private bool AdvanceToNextVideoPayload()
    {
        if (_paddingToSkip > 0)
        {
            if (!SkipBytes(_paddingToSkip))
            {
                _eof = true;
                return false;
            }
            _paddingToSkip = 0;
        }

        while (true)
        {
            int headerRead = ReadFull(_headerBuf, 0, 8);
            if (headerRead < 8)
            {
                _eof = true;
                return false;
            }

            uint sig = BinaryPrimitives.ReadUInt32BigEndian(_headerBuf.AsSpan(0, 4));
            if (!IsKnownPacket(sig))
            {
                _eof = true;
                return false;
            }

            uint blockSize = BinaryPrimitives.ReadUInt32BigEndian(_headerBuf.AsSpan(4, 4));
            if (sig != SFV_SIG_BE || blockSize < 8)
            {
                if (!SkipBytes(blockSize))
                {
                    _eof = true;
                    return false;
                }
                continue;
            }

            // Read bytes 8..15 of the @SFV chunk (dataOffset, paddingSize, chno, ..., dataType)
            if (ReadFull(_headerBuf, 8, 8) < 8)
            {
                _eof = true;
                return false;
            }

            ushort dataOffset = BinaryPrimitives.ReadUInt16BigEndian(_headerBuf.AsSpan(8, 2));
            ushort paddingSize = BinaryPrimitives.ReadUInt16BigEndian(_headerBuf.AsSpan(10, 2));
            byte dataType = (byte)(_headerBuf[15] & 0x03);

            long remainingInBlock = (long)blockSize - 8;
            if (dataType != 0 || dataOffset < 8)
            {
                if (!SkipBytes(remainingInBlock))
                {
                    _eof = true;
                    return false;
                }
                continue;
            }

            long extraHeaderToSkip = dataOffset - 8;
            long payloadLen = (long)blockSize - dataOffset - paddingSize;
            if (payloadLen <= 0 || extraHeaderToSkip + payloadLen + paddingSize > remainingInBlock)
            {
                if (!SkipBytes(remainingInBlock))
                {
                    _eof = true;
                    return false;
                }
                continue;
            }

            if (extraHeaderToSkip > 0 && !SkipBytes(extraHeaderToSkip))
            {
                _eof = true;
                return false;
            }

            _payloadRemaining = (int)payloadLen;
            _paddingToSkip = paddingSize;
            return true;
        }
    }

    private async ValueTask<bool> AdvanceToNextVideoPayloadAsync(CancellationToken cancellationToken)
    {
        if (_paddingToSkip > 0)
        {
            if (!await SkipBytesAsync(_paddingToSkip, cancellationToken).ConfigureAwait(false))
            {
                _eof = true;
                return false;
            }
            _paddingToSkip = 0;
        }

        while (true)
        {
            int headerRead = await ReadFullAsync(_headerBuf.AsMemory(0, 8), cancellationToken).ConfigureAwait(false);
            if (headerRead < 8)
            {
                _eof = true;
                return false;
            }

            uint sig = BinaryPrimitives.ReadUInt32BigEndian(_headerBuf.AsSpan(0, 4));
            if (!IsKnownPacket(sig))
            {
                _eof = true;
                return false;
            }

            uint blockSize = BinaryPrimitives.ReadUInt32BigEndian(_headerBuf.AsSpan(4, 4));
            if (sig != SFV_SIG_BE || blockSize < 8)
            {
                if (!await SkipBytesAsync(blockSize, cancellationToken).ConfigureAwait(false))
                {
                    _eof = true;
                    return false;
                }
                continue;
            }

            if (await ReadFullAsync(_headerBuf.AsMemory(8, 8), cancellationToken).ConfigureAwait(false) < 8)
            {
                _eof = true;
                return false;
            }

            ushort dataOffset = BinaryPrimitives.ReadUInt16BigEndian(_headerBuf.AsSpan(8, 2));
            ushort paddingSize = BinaryPrimitives.ReadUInt16BigEndian(_headerBuf.AsSpan(10, 2));
            byte dataType = (byte)(_headerBuf[15] & 0x03);

            long remainingInBlock = (long)blockSize - 8;
            if (dataType != 0 || dataOffset < 8)
            {
                if (!await SkipBytesAsync(remainingInBlock, cancellationToken).ConfigureAwait(false))
                {
                    _eof = true;
                    return false;
                }
                continue;
            }

            long extraHeaderToSkip = dataOffset - 8;
            long payloadLen = (long)blockSize - dataOffset - paddingSize;
            if (payloadLen <= 0 || extraHeaderToSkip + payloadLen + paddingSize > remainingInBlock)
            {
                if (!await SkipBytesAsync(remainingInBlock, cancellationToken).ConfigureAwait(false))
                {
                    _eof = true;
                    return false;
                }
                continue;
            }

            if (extraHeaderToSkip > 0 && !await SkipBytesAsync(extraHeaderToSkip, cancellationToken).ConfigureAwait(false))
            {
                _eof = true;
                return false;
            }

            _payloadRemaining = (int)payloadLen;
            _paddingToSkip = paddingSize;
            return true;
        }
    }

    private int ReadFull(byte[] buffer, int offset, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = _source.Read(buffer, offset + total, count - total);
            if (n == 0)
                break;
            total += n;
        }
        return total;
    }

    private async ValueTask<int> ReadFullAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await _source.ReadAsync(buffer[total..], cancellationToken).ConfigureAwait(false);
            if (n == 0)
                break;
            total += n;
        }
        return total;
    }

    private bool SkipBytes(long count)
    {
        if (count <= 0)
            return true;

        if (_source.CanSeek)
        {
            long target = _source.Position + count;
            if (target > _source.Length)
            {
                _source.Position = _source.Length;
                return false;
            }
            _source.Seek(count, SeekOrigin.Current);
            return true;
        }

        byte[] discard = ArrayPool<byte>.Shared.Rent((int)Math.Min(count, 16384));
        try
        {
            long remaining = count;
            while (remaining > 0)
            {
                int n = _source.Read(discard, 0, (int)Math.Min(remaining, discard.Length));
                if (n == 0)
                    return false;
                remaining -= n;
            }
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(discard);
        }
    }

    private async ValueTask<bool> SkipBytesAsync(long count, CancellationToken cancellationToken)
    {
        if (count <= 0)
            return true;

        if (_source.CanSeek)
        {
            long target = _source.Position + count;
            if (target > _source.Length)
            {
                _source.Position = _source.Length;
                return false;
            }
            _source.Seek(count, SeekOrigin.Current);
            return true;
        }

        byte[] discard = ArrayPool<byte>.Shared.Rent((int)Math.Min(count, 16384));
        try
        {
            long remaining = count;
            while (remaining > 0)
            {
                int n = await _source.ReadAsync(discard.AsMemory(0, (int)Math.Min(remaining, discard.Length)), cancellationToken)
                    .ConfigureAwait(false);
                if (n == 0)
                    return false;
                remaining -= n;
            }
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(discard);
        }
    }

    private static bool IsKnownPacket(uint sigBe) =>
        sigBe is CRID_SIG_BE or SFV_SIG_BE or SFA_SIG_BE or SBT_SIG_BE or CUE_SIG_BE or ALP_SIG_BE;

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            if (disposing && !_leaveOpen)
                _source.Dispose();
        }
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            if (!_leaveOpen)
                await _source.DisposeAsync().ConfigureAwait(false);
        }
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
