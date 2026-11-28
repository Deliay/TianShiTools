using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace TianShiTools.AssetBundle.Unity.Endfield;

/// <summary>
/// Custom AES substitution and sampled stream transform used by Endfield aggregate bundles.
/// Ported from AKEDatabase's UnityPy EndfieldCipher helper.
/// </summary>
public static class EndfieldCipher
{
    private static ReadOnlySpan<byte> Key =>
    [
        0x3A, 0xF1, 0x8C, 0x47, 0xB2, 0x09, 0x6D, 0xEE,
        0x51, 0x24, 0x90, 0x7C, 0x18, 0xD3, 0xA4, 0x62,
    ];

    private static ReadOnlySpan<byte> Iv =>
    [
        0xC7, 0x12, 0x5E, 0xA9, 0x04, 0xDB, 0x33, 0x88,
        0xF2, 0x0E, 0x77, 0x49, 0x65, 0xBA, 0x1C, 0x93,
    ];

    private static ReadOnlySpan<byte> SBox =>
    [
        0xE4, 0xB9, 0x45, 0x07, 0x92, 0x82, 0x2F, 0x43, 0xF5, 0xC9, 0x22, 0x25, 0xA9, 0x4F, 0x46, 0x6D,
        0x4A, 0x71, 0x8B, 0x6C, 0x8C, 0xEB, 0xB2, 0xAC, 0xCF, 0x0C, 0x9E, 0x01, 0x38, 0x32, 0xD3, 0x93,
        0x98, 0x63, 0xDA, 0x96, 0xE5, 0xC4, 0xC3, 0x6B, 0x7F, 0x26, 0x72, 0xD7, 0x97, 0xD5, 0x80, 0xBC,
        0x5D, 0xBB, 0x55, 0x67, 0x10, 0x73, 0xB3, 0x8D, 0xE2, 0x35, 0x29, 0x47, 0xA8, 0x60, 0x3F, 0xC5,
        0xEF, 0x68, 0xEC, 0xBE, 0xAB, 0xC6, 0xB8, 0x5C, 0xD8, 0x15, 0x09, 0x54, 0xF3, 0x7A, 0x40, 0xA2,
        0x30, 0x0A, 0xDC, 0x53, 0xFA, 0xDB, 0xF1, 0x78, 0xDE, 0xAD, 0xF0, 0xB5, 0xC1, 0x81, 0x9F, 0x3E,
        0x83, 0x90, 0x31, 0xF2, 0xFB, 0x21, 0x28, 0x85, 0x06, 0xCA, 0xCD, 0x1E, 0xD4, 0x3C, 0xA0, 0xC8,
        0x23, 0x16, 0x6E, 0x89, 0x1D, 0xE7, 0xEE, 0x5E, 0x42, 0xBD, 0xCB, 0x13, 0x50, 0xA6, 0x4E, 0x49,
        0x58, 0xDF, 0x2C, 0x84, 0x87, 0xB6, 0x91, 0x52, 0xDD, 0x19, 0xF9, 0x2B, 0x4D, 0x77, 0xBA, 0x04,
        0xA5, 0x41, 0xCE, 0x94, 0x3D, 0x5F, 0xFC, 0x9B, 0x79, 0x9A, 0x7E, 0x65, 0x5A, 0xB1, 0x66, 0x34,
        0x56, 0xA7, 0x1A, 0xBF, 0xEA, 0x7D, 0x27, 0x0B, 0x59, 0x2E, 0xAE, 0x14, 0x33, 0xC0, 0x51, 0x39,
        0xC7, 0x3A, 0x2A, 0x9D, 0xF4, 0x7C, 0xCC, 0xD1, 0xD6, 0x70, 0x37, 0x0E, 0x75, 0x02, 0x1B, 0xE3,
        0xE9, 0x48, 0x0D, 0x24, 0x2D, 0xF7, 0xD2, 0xB7, 0xAF, 0xA3, 0xA1, 0x64, 0x7B, 0xED, 0xF8, 0x05,
        0x95, 0x3B, 0x74, 0xFD, 0x62, 0xD0, 0x0F, 0xFF, 0x4B, 0xAA, 0x88, 0x5B, 0x03, 0xB4, 0xE8, 0x9C,
        0xB0, 0x17, 0x1C, 0x76, 0x57, 0xE0, 0xA4, 0x44, 0x20, 0xD9, 0x8E, 0x11, 0x86, 0x69, 0x36, 0xFE,
        0x4C, 0x6F, 0x61, 0x6A, 0x8F, 0xE1, 0x18, 0x8A, 0x12, 0x99, 0xE6, 0x1F, 0x00, 0x08, 0xF6, 0xC2,
    ];

    private readonly record struct CounterEntry(int Position, int Multiplier, byte IndexMask, byte OutputMask);

    private readonly record struct CounterTable(byte Mask, CounterEntry[] Entries);

    private readonly record struct StorageBlockKey(byte[] Template, CounterTable Low, CounterTable High);

    private static readonly StorageBlockKey KeyB0C1DD0B = new(
        [0xD1, 0x9A, 0x00, 0x00, 0x83, 0x00, 0x00, 0x94, 0x00, 0x00, 0x6B, 0x7C, 0x00, 0x49, 0xEE, 0x00],
        new CounterTable(0xF6,
        [
            new CounterEntry(12, 2, 0x5E, 0x83),
            new CounterEntry(9, 1, 0x2E, 0x6F),
            new CounterEntry(6, 1, 0x5B, 0x46),
            new CounterEntry(3, 3, 0xF9, 0x82),
        ]),
        new CounterTable(0xF7,
        [
            new CounterEntry(8, 3, 0xDB, 0x20),
            new CounterEntry(5, 2, 0x4B, 0x0B),
            new CounterEntry(2, 1, 0xCD, 0x27),
            new CounterEntry(15, 1, 0xF8, 0xC8),
        ])
    );

    private static readonly StorageBlockKey KeyB0C9DD0B = new(
        [0xE8, 0x4F, 0x00, 0x00, 0x04, 0x00, 0x00, 0xDE, 0x00, 0x00, 0x03, 0xAF, 0x00, 0x40, 0xE5, 0x00],
        new CounterTable(0x03,
        [
            new CounterEntry(12, 2, 0x5A, 0x02),
            new CounterEntry(9, 1, 0xEF, 0xA0),
            new CounterEntry(6, 1, 0x53, 0x74),
            new CounterEntry(3, 3, 0x04, 0x71),
        ]),
        new CounterTable(0x39,
        [
            new CounterEntry(8, 3, 0x85, 0xDB),
            new CounterEntry(5, 2, 0x31, 0x4E),
            new CounterEntry(2, 1, 0xA2, 0x53),
            new CounterEntry(15, 1, 0x6C, 0x2B),
        ])
    );

    private static readonly byte[] RoundKeys = BuildRoundKeys();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte XTime(byte v) => (byte)((v << 1) ^ ((v & 0x80) != 0 ? 0x1B : 0));

    private static byte[] BuildRoundKeys()
    {
        var keys = new byte[11 * 16];
        Key.CopyTo(keys);
        var sbox = SBox;

        byte rc = 1;
        for (var i = 4; i < 44; i++)
        {
            var dst = i * 4;
            var prev = dst - 4;
            var prev4 = dst - 16;

            if ((i & 3) == 0)
            {
                keys[dst] = (byte)(sbox[keys[prev + 1]] ^ rc ^ keys[prev4]);
                keys[dst + 1] = (byte)(sbox[keys[prev + 2]] ^ keys[prev4 + 1]);
                keys[dst + 2] = (byte)(sbox[keys[prev + 3]] ^ keys[prev4 + 2]);
                keys[dst + 3] = (byte)(sbox[keys[prev]] ^ keys[prev4 + 3]);
                rc = XTime(rc);
            }
            else
            {
                keys[dst] = (byte)(keys[prev] ^ keys[prev4]);
                keys[dst + 1] = (byte)(keys[prev + 1] ^ keys[prev4 + 1]);
                keys[dst + 2] = (byte)(keys[prev + 2] ^ keys[prev4 + 2]);
                keys[dst + 3] = (byte)(keys[prev + 3] ^ keys[prev4 + 3]);
            }
        }

        return keys;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetStorageBlockKey(uint keyId, out StorageBlockKey parameters)
    {
        switch (keyId)
        {
            case 0xB0C1DD0Bu:
                parameters = KeyB0C1DD0B;
                return true;
            case 0xB0C9DD0Bu:
                parameters = KeyB0C9DD0B;
                return true;
            default:
                parameters = default;
                return false;
        }
    }

    public static byte[]? CryptExtendedBlock(ReadOnlySpan<byte> data, uint keyId)
    {
        if (!TryGetStorageBlockKey(keyId, out _))
            return null;

        var output = new byte[data.Length];
        TryCryptExtendedBlock(data, output, keyId);
        return output;
    }

    public static bool TryCryptExtendedBlock(ReadOnlySpan<byte> data, Span<byte> output, uint keyId)
    {
        if (!TryGetStorageBlockKey(keyId, out var parameters))
            return false;

        if (output.Length < data.Length)
            throw new ArgumentException("Output buffer is smaller than input data.", nameof(output));

        Span<byte> stream = stackalloc byte[16];
        parameters.Template.CopyTo(stream);

        Span<byte> products = stackalloc byte[4];
        products[0] = 0;

        for (int counter = 0, start = 0; start < data.Length; counter++, start += 16)
        {
            ApplyCounterTable(parameters.Low, (byte)(counter & 0xFF), stream, products);
            if ((counter & 0xFF) == 0)
            {
                ApplyCounterTable(parameters.High, (byte)((counter >> 8) & 0xFF), stream, products);
            }

            var remaining = data.Length - start;
            if (remaining >= 16)
            {
                var vData = Vector128.Create(data.Slice(start, 16));
                var vStream = Vector128.Create(stream);
                (vData ^ vStream).CopyTo(output.Slice(start, 16));
            }
            else
            {
                for (var i = 0; i < remaining; i++)
                {
                    output[start + i] = (byte)(data[start + i] ^ stream[i]);
                }
            }
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyCounterTable(CounterTable table, byte counterByte, Span<byte> stream, Span<byte> products)
    {
        var sbox = SBox;
        var x = sbox[counterByte ^ table.Mask];
        var doubled = XTime(x);
        products[1] = x;
        products[2] = doubled;
        products[3] = (byte)(doubled ^ x);

        var entries = table.Entries;
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            stream[entry.Position] = (byte)(sbox[products[entry.Multiplier] ^ entry.IndexMask] ^ entry.OutputMask);
        }
    }

    private static void EncryptBlock(ReadOnlySpan<byte> block, Span<byte> state)
    {
        var roundKeys = RoundKeys.AsSpan();
        var sbox = SBox;

        (Vector128.Create(block) ^ Vector128.Create(roundKeys[..16])).CopyTo(state);

        Span<byte> tmp = stackalloc byte[16];
        for (var rnd = 1; rnd <= 10; rnd++)
        {
            for (var i = 0; i < 16; i++)
            {
                tmp[i] = sbox[state[i]];
            }

            // Unrolled ShiftRows
            state[0] = tmp[0];
            state[1] = tmp[5];
            state[2] = tmp[10];
            state[3] = tmp[15];
            state[4] = tmp[4];
            state[5] = tmp[9];
            state[6] = tmp[14];
            state[7] = tmp[3];
            state[8] = tmp[8];
            state[9] = tmp[13];
            state[10] = tmp[2];
            state[11] = tmp[7];
            state[12] = tmp[12];
            state[13] = tmp[1];
            state[14] = tmp[6];
            state[15] = tmp[11];

            // MixColumns
            if (rnd != 10)
            {
                for (var c = 0; c < 16; c += 4)
                {
                    var a = state[c];
                    var b = state[c + 1];
                    var d = state[c + 2];
                    var e = state[c + 3];
                    var t = (byte)(a ^ b ^ d ^ e);
                    state[c] = (byte)(a ^ t ^ XTime((byte)(a ^ b)));
                    state[c + 1] = (byte)(b ^ t ^ XTime((byte)(b ^ d)));
                    state[c + 2] = (byte)(d ^ t ^ XTime((byte)(d ^ e)));
                    state[c + 3] = (byte)(e ^ t ^ XTime((byte)(e ^ a)));
                }
            }

            (Vector128.Create(state) ^ Vector128.Create(roundKeys.Slice(rnd * 16, 16))).CopyTo(state);
        }
    }

    private static void ContinuousInPlace(Span<byte> data)
    {
        Span<byte> previous = stackalloc byte[16];
        Span<byte> stream = stackalloc byte[16];
        Iv.CopyTo(previous);
        var sbox = SBox;

        const ulong maskConst = 0xF19AB7752CDD0196UL;

        for (var pos = 0; pos < data.Length; pos += 16)
        {
            EncryptBlock(previous, stream);
            var remaining = data.Length - pos;
            if (remaining >= 16)
            {
                var slice = data.Slice(pos, 16);
                (Vector128.Create(slice) ^ Vector128.Create(stream)).CopyTo(slice);
            }
            else
            {
                for (var i = 0; i < remaining; i++)
                {
                    data[pos + i] ^= stream[i];
                }
            }

            for (var i = 0; i < 16; i++)
            {
                var v = (byte)(stream[i] ^ (31 * i) ^ (byte)((maskConst >> (8 * (i & 7))) & 0xFF));
                previous[i] = sbox[(byte)((v >> 5) | (v << 3))];
            }
        }
    }

    public static byte[] Crypt(ReadOnlySpan<byte> data)
    {
        var output = data.ToArray();
        CryptInPlace(output);
        return output;
    }

    public static void Crypt(ReadOnlySpan<byte> data, Span<byte> output)
    {
        if (output.Length < data.Length)
            throw new ArgumentException("Output buffer is smaller than input data.", nameof(output));

        var target = output[..data.Length];
        data.CopyTo(target);
        CryptInPlace(target);
    }

    public static void CryptInPlace(Span<byte> data)
    {
        if (data.Length <= 256)
        {
            ContinuousInPlace(data);
            return;
        }

        var blocks = data.Length / 16;
        var count = Math.Min(blocks, 256);
        var step = blocks > 256 ? 1 : Math.Max(256 / blocks, 1);

        Span<byte> sampled = stackalloc byte[256];
        sampled.Clear();
        for (var i = 0; i < count; i++)
        {
            data.Slice(i * 16, step).CopyTo(sampled.Slice(i * step, step));
        }

        ContinuousInPlace(sampled);

        for (var i = 0; i < count; i++)
        {
            sampled.Slice(i * step, step).CopyTo(data.Slice(i * 16, step));
        }
    }
}
