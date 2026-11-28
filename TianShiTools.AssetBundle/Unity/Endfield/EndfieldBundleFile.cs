using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using K4os.Compression.LZ4;

namespace TianShiTools.AssetBundle.Unity.Endfield;

public sealed class UnsupportedStorageBlockException(string message) : IOException(message);

public readonly record struct EndfieldBundleNode(string Path, long Offset, long Size, uint Flags);

public sealed class EndfieldBundleFile
{
    public const int MaxOutputSize = EndfieldLz4.MaxOutputSize;

    private readonly StoredBlock[] _blocks;
    private readonly long[] _blockEnds;
    private readonly byte[]?[] _decodedBlocks;
    private readonly string?[] _blockErrors;
    private readonly Lock _decodeLock = new();

    public IReadOnlyList<EndfieldBundleNode> Nodes { get; }

    private readonly record struct StoredBlock(int UncompressedSize, ushort Flags, bool HasExtension, uint ExtensionKeyId, int DataOffset, int CompressedSize);

    private readonly byte[] _rawData;

    private EndfieldBundleFile(byte[] rawData, StoredBlock[] blocks, EndfieldBundleNode[] nodes)
    {
        _rawData = rawData;
        _blocks = blocks;
        Nodes = nodes;
        _decodedBlocks = new byte[blocks.Length][];
        _blockErrors = new string[blocks.Length];
        _blockEnds = new long[blocks.Length];

        long end = 0;
        for (var i = 0; i < blocks.Length; i++)
        {
            end += blocks[i].UncompressedSize;
            _blockEnds[i] = end;
        }
    }

    public static bool IsEndfieldBundle(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
            return false;

        var first = BinaryPrimitives.ReadUInt32BigEndian(data[..4]);
        var second = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4, 4));
        var value = first ^ 0x4A92F0CDu;
        var expected = ((4u * value) & 0xFFFF0000u) ^ BitOperations.RotateLeft(value, 18) ^ 0xD8B1E637u;
        return second == expected;
    }

    public static EndfieldBundleFile Parse(byte[] data)
    {
        if (!IsEndfieldBundle(data))
            throw new InvalidDataException("Invalid Endfield bundle signature");

        var cursor = new SpanCursor(data);
        cursor.Skip(8);

        // >HIIIIHIHIHB
        var cl = cursor.ReadUInt16BE();
        var fm = cursor.ReadUInt32BE();
        var em = cursor.ReadUInt32BE();
        var sl = cursor.ReadUInt32BE();
        var fe = cursor.ReadUInt32BE();
        var uh = cursor.ReadUInt16BE();
        _ = cursor.ReadUInt32BE();
        var ul = cursor.ReadUInt16BE();
        var sh = cursor.ReadUInt32BE();
        var ch = cursor.ReadUInt16BE();
        _ = cursor.ReadByte();

        var csize = DecodeSize(ch, cl);
        var usize = DecodeSize(uh, ul);
        var flags = fe ^ fm ^ 0xA7F49310u;
        var enc = em ^ fm;
        _ = DecodeLong(sh, sl, 46);

        if (enc != 8 || (flags & 0x80u) != 0)
            throw new InvalidDataException($"Unsupported Endfield header: encFlags={enc}, flags=0x{flags:x}");

        if (csize > MaxOutputSize || usize > MaxOutputSize)
            throw new InvalidDataException("Endfield metadata exceeds output limit");

        if (cursor.Position < 48)
            cursor.Skip(48 - cursor.Position);

        var metadataRaw = cursor.ReadSlice((int)csize);
        if ((flags & 0x200u) != 0)
        {
            var pad = (int)((16 - (csize % 16)) % 16);
            cursor.Skip(pad);
        }

        var mode = flags & 63u;
        byte[]? rentedMetadata = null;
        try
        {
            ReadOnlySpan<byte> metadata;
            if (mode == 3)
            {
                var csizeInt = (int)csize;
                var usizeInt = (int)usize;
                var decryptedPool = ArrayPool<byte>.Shared.Rent(csizeInt);
                try
                {
                    EndfieldCipher.Crypt(metadataRaw, decryptedPool.AsSpan(0, csizeInt));
                    rentedMetadata = ArrayPool<byte>.Shared.Rent(usizeInt);
                    var decoded = LZ4Codec.Decode(decryptedPool, 0, csizeInt, rentedMetadata, 0, usizeInt);
                    if (decoded != usizeInt)
                        throw new InvalidDataException($"Endfield metadata LZ4 size mismatch: {decoded} != {usize}");
                    metadata = rentedMetadata.AsSpan(0, usizeInt);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(decryptedPool);
                }
            }
            else if (mode == 0)
            {
                metadata = metadataRaw;
            }
            else
            {
                throw new InvalidDataException($"Unsupported Endfield metadata compression: {mode}");
            }

            if (metadata.Length != (int)usize)
                throw new InvalidDataException("Endfield metadata size mismatch");

            var m = new SpanCursor(metadata);
            var blockCount = DecodeCount(ref m, 0x8A7BF723u, 0x91CE0A4Fu);
            var storedBlocks = new StoredBlock[blockCount];
            long total = 0;

            for (var i = 0; i < blockCount; i++)
            {
                var buh = m.ReadUInt16BE();
                var bch = m.ReadUInt16BE();
                var bul = m.ReadUInt16BE();
                var bef = m.ReadUInt16BE();
                var bcl = m.ReadUInt16BE();

                bef ^= 0x9CD6;
                var low = bef & 0xFF;
                var high = bef >> 8;
                var rotated = RotateLeft16((ushort)(((low ^ high) << 8) | low), 14);
                var bf = (ushort)(bul ^ rotated ^ 0x523F);

                var hasExt = (bf & 0x80) != 0;
                var extKeyId = hasExt ? m.ReadUInt32BE() : 0u;
                var us = DecodeSize(buh, bul);
                var cs = DecodeSize(bch, bcl);
                total += us;

                if (total > MaxOutputSize || cs > (uint)data.Length)
                    throw new InvalidDataException("Endfield payload exceeds bounds");

                var dataOffset = cursor.Position;
                cursor.Skip((int)cs);
                storedBlocks[i] = new StoredBlock((int)us, bf, hasExt, extKeyId, dataOffset, (int)cs);
            }

            var nodeCount = DecodeCount(ref m, 0x5DE50A6Bu, 0xE4C1D9F2u);
            var nodes = new EndfieldBundleNode[nodeCount];
            long materialized = 0;

            for (var i = 0; i < nodeCount; i++)
            {
                var nef = m.ReadUInt32BE();
                var nsh = m.ReadUInt32BE();
                var nol = m.ReadUInt32BE();
                var noh = m.ReadUInt32BE();
                var name = m.ReadObfuscatedName();
                var nsl = m.ReadUInt32BE();

                nef ^= 0x8E06A9F8u;
                var low = nef & 0xFFFFu;
                var high = nef >> 16;
                var nf = BitOperations.RotateLeft(((high ^ low) << 16) | low, 14) ^ 0xF13927C4u ^ nsh;

                var offset = (long)DecodeLong(noh, nol, 14);
                var size = (long)DecodeLong(nsh, nsl, 14);
                materialized += size;

                if (materialized > MaxOutputSize)
                    throw new InvalidDataException("Endfield materialized nodes exceed output limit");
                if (string.IsNullOrEmpty(name) || offset < 0 || size < 0 || offset + size > total)
                    throw new InvalidDataException($"Invalid Endfield node range: {name}");

                nodes[i] = new EndfieldBundleNode(name, offset, size, nf);
            }

            if (m.Position != metadata.Length)
                throw new InvalidDataException("Trailing Endfield metadata");

            if (cursor.Position != data.Length)
                throw new InvalidDataException("Trailing Endfield bundle bytes");

            return new EndfieldBundleFile(data, storedBlocks, nodes);
        }
        finally
        {
            if (rentedMetadata is not null)
                ArrayPool<byte>.Shared.Return(rentedMetadata);
        }
    }

    public Stream OpenNodeStream(EndfieldBundleNode node) => new NodeStream(this, node);

    private byte[] GetDecodedBlock(int index)
    {
        var cached = Volatile.Read(ref _decodedBlocks[index]);
        if (cached is not null)
            return cached;

        var err = Volatile.Read(ref _blockErrors[index]);
        if (err is not null)
            throw new UnsupportedStorageBlockException(err);

        lock (_decodeLock)
        {
            cached = _decodedBlocks[index];
            if (cached is not null)
                return cached;

            err = _blockErrors[index];
            if (err is not null)
                throw new UnsupportedStorageBlockException(err);

            var block = _blocks[index];
            var raw = _rawData.AsSpan(block.DataOffset, block.CompressedSize);
            var mode = block.Flags & 63;

            byte[] decoded;
            if (block.HasExtension)
            {
                if (block.Flags != 0x85)
                {
                    var msg = $"Endfield block flags=0x{block.Flags:x}, extension={block.ExtensionKeyId:x8}";
                    Volatile.Write(ref _blockErrors[index], msg);
                    throw new UnsupportedStorageBlockException(msg);
                }

                var temp = ArrayPool<byte>.Shared.Rent(raw.Length);
                try
                {
                    var tempSpan = temp.AsSpan(0, raw.Length);
                    if (!EndfieldCipher.TryCryptExtendedBlock(raw, tempSpan, block.ExtensionKeyId))
                    {
                        var msg = $"Endfield block flags=0x{block.Flags:x}, extension={block.ExtensionKeyId:x8}";
                        Volatile.Write(ref _blockErrors[index], msg);
                        throw new UnsupportedStorageBlockException(msg);
                    }

                    decoded = EndfieldLz4.Decompress(tempSpan, block.UncompressedSize);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(temp);
                }
            }
            else if (mode == 5)
            {
                var temp = ArrayPool<byte>.Shared.Rent(raw.Length);
                try
                {
                    var tempSpan = temp.AsSpan(0, raw.Length);
                    EndfieldCipher.Crypt(raw, tempSpan);
                    decoded = EndfieldLz4.Decompress(tempSpan, block.UncompressedSize);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(temp);
                }
            }
            else if (mode == 0)
            {
                decoded = raw.ToArray();
            }
            else
            {
                throw new InvalidDataException($"Unsupported Endfield block compression: {mode}");
            }

            if (decoded.Length != block.UncompressedSize)
                throw new InvalidDataException("Endfield block size mismatch");

            Volatile.Write(ref _decodedBlocks[index], decoded);
            return decoded;
        }
    }

    private static uint DecodeSize(ushort high, ushort low)
    {
        var combined = (uint)(((high ^ low ^ 0xA121) & 0xFFFF) << 16) | low;
        return BitOperations.RotateLeft(combined, 14) ^ 0xF74324EEu;
    }

    private static ulong DecodeLong(uint high, uint low, int rotation)
    {
        var combined = ((ulong)(high ^ low ^ 0xDAD76848u) << 32) | low;
        return BitOperations.RotateLeft(combined, rotation) ^ 0xA4F1A11747816520UL;
    }

    private static int DecodeCount(ref SpanCursor cursor, uint mask, uint finalMask)
    {
        var maskLe = BinaryPrimitives.ReverseEndianness(mask);
        var value = cursor.ReadUInt32BE() ^ maskLe;
        var low = value & 0xFFFFu;
        var high = value >> 16;
        var count = BitOperations.RotateLeft(((low ^ high) << 16) | low, 14) ^ finalMask;
        if (count > 1_000_000u)
            throw new InvalidDataException($"Invalid Endfield table count: {count}");
        return (int)count;
    }

    private static ushort RotateLeft16(ushort value, int bits) =>
        (ushort)((value << bits) | (value >> (16 - bits)));

    private ref struct SpanCursor(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        public int Position { get; private set; }

        public void Skip(int count)
        {
            if (count < 0 || Position + count > _data.Length)
                throw new InvalidDataException($"Truncated Endfield data at offset {Position}");
            Position += count;
        }

        public ReadOnlySpan<byte> ReadSlice(int count)
        {
            if (count < 0 || Position + count > _data.Length)
                throw new InvalidDataException($"Truncated Endfield data at offset {Position}");
            var slice = _data.Slice(Position, count);
            Position += count;
            return slice;
        }

        public byte ReadByte() => ReadSlice(1)[0];

        public ushort ReadUInt16BE() => BinaryPrimitives.ReadUInt16BigEndian(ReadSlice(2));

        public uint ReadUInt32BE() => BinaryPrimitives.ReadUInt32BigEndian(ReadSlice(4));

        public string ReadObfuscatedName()
        {
            var remaining = _data[Position..];
            var maxSearch = Math.Min(remaining.Length, 32769);
            var len = remaining[..maxSearch].IndexOf((byte)0);
            if (len < 0 || len > 32768)
                throw new InvalidDataException("Endfield node name too long");

            var raw = remaining[..len];
            Position += len + 1;

            if (len == 0)
                return string.Empty;

            if (len <= 512)
            {
                Span<byte> decoded = stackalloc byte[len];
                for (var i = 0; i < len; i++)
                {
                    decoded[i] = (byte)(raw[i] ^ ((i ^ 0x97) & 0xFF));
                }

                return Encoding.UTF8.GetString(decoded);
            }

            var rented = ArrayPool<byte>.Shared.Rent(len);
            try
            {
                for (var i = 0; i < len; i++)
                {
                    rented[i] = (byte)(raw[i] ^ ((i ^ 0x97) & 0xFF));
                }

                return Encoding.UTF8.GetString(rented.AsSpan(0, len));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    private sealed class NodeStream(EndfieldBundleFile owner, EndfieldBundleNode node) : Stream
    {
        private long _position;

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => node.Size;

        public override long Position
        {
            get => _position;
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value));
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_position >= node.Size || buffer.IsEmpty)
                return 0;

            var remaining = node.Size - _position;
            var toRead = (int)Math.Min(remaining, buffer.Length);
            var start = node.Offset + _position;
            var stop = start + toRead;

            var index = FindBlockIndex(owner._blockEnds, start);
            var destOffset = 0;

            while (start < stop)
            {
                var chunk = owner.GetDecodedBlock(index);
                var blockEnd = owner._blockEnds[index];
                var blockStart = index > 0 ? owner._blockEnds[index - 1] : 0;
                var end = Math.Min(blockEnd, stop);
                var sliceLen = (int)(end - start);

                chunk.AsSpan((int)(start - blockStart), sliceLen).CopyTo(buffer.Slice(destOffset, sliceLen));
                destOffset += sliceLen;
                start = end;
                index++;
            }

            _position += toRead;
            return toRead;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
                return ValueTask.FromCanceled<int>(cancellationToken);

            return ValueTask.FromResult(Read(buffer.Span));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled<int>(cancellationToken);

            return Task.FromResult(Read(buffer.AsSpan(offset, count)));
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var next = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => node.Size + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };

            if (next < 0)
                throw new IOException("Negative Endfield node offset");

            _position = next;
            return _position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private static int FindBlockIndex(long[] ends, long offset)
        {
            // bisect_right: first index where ends[index] > offset
            var lo = 0;
            var hi = ends.Length;
            while (lo < hi)
            {
                var mid = lo + ((hi - lo) >> 1);
                if (ends[mid] <= offset)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }
    }
}
