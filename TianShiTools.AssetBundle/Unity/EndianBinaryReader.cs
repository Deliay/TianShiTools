using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace TianShiTools.AssetBundle.Unity;

public sealed class EndianBinaryReader : IDisposable
{
    private readonly Stream _stream;
    private readonly bool _leaveOpen;

    public bool IsBigEndian { get; set; }

    public EndianBinaryReader(Stream stream, bool isBigEndian = true, bool leaveOpen = false)
    {
        _stream = stream;
        IsBigEndian = isBigEndian;
        _leaveOpen = leaveOpen;
    }

    public EndianBinaryReader(byte[] data, bool isBigEndian = true)
        : this(new MemoryStream(data, writable: false), isBigEndian, leaveOpen: false)
    {
    }

    public Stream BaseStream => _stream;

    public long Position
    {
        get => _stream.Position;
        set => _stream.Position = value;
    }

    public long Length => _stream.Length;

    public void Skip(long count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0)
            return;

        _stream.Position += count;
    }

    public byte ReadByte()
    {
        var b = _stream.ReadByte();
        if (b < 0)
            throw new EndOfStreamException();
        return (byte)b;
    }

    public bool ReadBoolean() => ReadByte() != 0;

    public byte[] ReadBytes(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0)
            return [];

        var buf = new byte[count];
        _stream.ReadExactly(buf);
        return buf;
    }

    public void ReadExactly(Span<byte> buffer) => _stream.ReadExactly(buffer);

    public short ReadInt16()
    {
        Span<byte> buf = stackalloc byte[2];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadInt16BigEndian(buf)
            : BinaryPrimitives.ReadInt16LittleEndian(buf);
    }

    public ushort ReadUInt16()
    {
        Span<byte> buf = stackalloc byte[2];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(buf)
            : BinaryPrimitives.ReadUInt16LittleEndian(buf);
    }

    public int ReadInt32()
    {
        Span<byte> buf = stackalloc byte[4];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(buf)
            : BinaryPrimitives.ReadInt32LittleEndian(buf);
    }

    public uint ReadUInt32()
    {
        Span<byte> buf = stackalloc byte[4];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(buf)
            : BinaryPrimitives.ReadUInt32LittleEndian(buf);
    }

    public long ReadInt64()
    {
        Span<byte> buf = stackalloc byte[8];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadInt64BigEndian(buf)
            : BinaryPrimitives.ReadInt64LittleEndian(buf);
    }

    public ulong ReadUInt64()
    {
        Span<byte> buf = stackalloc byte[8];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadUInt64BigEndian(buf)
            : BinaryPrimitives.ReadUInt64LittleEndian(buf);
    }

    public float ReadSingle()
    {
        Span<byte> buf = stackalloc byte[4];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadSingleBigEndian(buf)
            : BinaryPrimitives.ReadSingleLittleEndian(buf);
    }

    public double ReadDouble()
    {
        Span<byte> buf = stackalloc byte[8];
        _stream.ReadExactly(buf);
        return IsBigEndian
            ? BinaryPrimitives.ReadDoubleBigEndian(buf)
            : BinaryPrimitives.ReadDoubleLittleEndian(buf);
    }

    public string ReadStringToNull(int maxLength = 32768)
    {
        Span<byte> stackBuf = stackalloc byte[256];
        byte[]? rented = null;
        var count = 0;

        try
        {
            while (count < maxLength)
            {
                var b = _stream.ReadByte();
                if (b <= 0)
                    break;

                if (rented is null)
                {
                    if (count < stackBuf.Length)
                    {
                        stackBuf[count++] = (byte)b;
                        continue;
                    }

                    rented = ArrayPool<byte>.Shared.Rent(Math.Min(maxLength, 512));
                    stackBuf.CopyTo(rented);
                }
                else if (count == rented.Length)
                {
                    var next = ArrayPool<byte>.Shared.Rent(Math.Min(maxLength, rented.Length * 2));
                    rented.AsSpan(0, count).CopyTo(next);
                    ArrayPool<byte>.Shared.Return(rented);
                    rented = next;
                }

                rented[count++] = (byte)b;
            }

            if (count == 0)
                return string.Empty;

            return rented is null
                ? Encoding.UTF8.GetString(stackBuf[..count])
                : Encoding.UTF8.GetString(rented.AsSpan(0, count));
        }
        finally
        {
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public void SkipStringToNull(int maxLength = 32768)
    {
        var count = 0;
        while (count < maxLength)
        {
            var b = _stream.ReadByte();
            if (b <= 0)
                break;
            count++;
        }
    }

    public string ReadAlignedString()
    {
        var length = ReadInt32();
        if (length < 0)
            throw new InvalidDataException($"Negative string length: {length}");
        if (length == 0)
            return string.Empty;

        string result;
        if (length <= 512)
        {
            Span<byte> buf = stackalloc byte[length];
            _stream.ReadExactly(buf);
            result = Encoding.UTF8.GetString(buf);
        }
        else
        {
            var rented = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                var span = rented.AsSpan(0, length);
                _stream.ReadExactly(span);
                result = Encoding.UTF8.GetString(span);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        AlignStream(4);
        return result;
    }

    public void SkipAlignedString()
    {
        var length = ReadInt32();
        if (length < 0)
            throw new InvalidDataException($"Negative string length: {length}");
        if (length == 0)
            return;

        Skip(length);
        AlignStream(4);
    }

    public byte[] ReadByteArray()
    {
        var length = ReadInt32();
        if (length < 0)
            throw new InvalidDataException($"Negative byte array length: {length}");
        return ReadBytes(length);
    }

    public void SkipByteArray()
    {
        var length = ReadInt32();
        if (length < 0)
            throw new InvalidDataException($"Negative byte array length: {length}");
        Skip(length);
    }

    public int[] ReadInt32Array()
    {
        var count = ReadInt32();
        if (count < 0)
            throw new InvalidDataException($"Negative array length: {count}");
        if (count == 0)
            return [];

        var result = new int[count];
        _stream.ReadExactly(MemoryMarshal.AsBytes(result.AsSpan()));
        if (IsBigEndian == BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(result, result);
        }

        return result;
    }

    public void SkipInt32Array()
    {
        var count = ReadInt32();
        if (count < 0)
            throw new InvalidDataException($"Negative array length: {count}");
        Skip((long)count * sizeof(int));
    }

    public void AlignStream(int alignment = 4)
    {
        var mod = _stream.Position % alignment;
        if (mod != 0)
        {
            _stream.Position += alignment - mod;
        }
    }

    public void Dispose()
    {
        if (!_leaveOpen)
            _stream.Dispose();
    }
}
