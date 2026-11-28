using System.Buffers.Binary;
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
        var bytes = new List<byte>(64);
        while (bytes.Count < maxLength)
        {
            var b = _stream.ReadByte();
            if (b <= 0)
                break;
            bytes.Add((byte)b);
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    public string ReadAlignedString()
    {
        var length = ReadInt32();
        if (length < 0)
            throw new InvalidDataException($"Negative string length: {length}");
        if (length == 0)
            return string.Empty;

        var data = ReadBytes(length);
        AlignStream(4);
        return Encoding.UTF8.GetString(data);
    }

    public byte[] ReadByteArray()
    {
        var length = ReadInt32();
        if (length < 0)
            throw new InvalidDataException($"Negative byte array length: {length}");
        return ReadBytes(length);
    }

    public int[] ReadInt32Array()
    {
        var count = ReadInt32();
        if (count < 0)
            throw new InvalidDataException($"Negative array length: {count}");
        var result = new int[count];
        for (var i = 0; i < count; i++)
            result[i] = ReadInt32();
        return result;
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
