/*
 * XXTEA encryption algorithm library for .NET
 *
 * Encryption Algorithm Authors:
 *   David J. Wheeler
 *   Roger M. Needham
 *
 * Original Code Author: Ma Bingyao <mabingyao@gmail.com>
 * Modified for BydTools.Utils
 *
 * The MIT License (MIT)
 * Copyright (c) 2008-2016 Ma Bingyao
 */

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace BydTools.Utils.Crypto;

/// <summary>
/// XXTEA (Corrected Block TEA) encryption algorithm implementation
/// </summary>
public sealed class XXTEA
{
    private static readonly UTF8Encoding utf8 = new();
    private const uint Delta = 0x9E3779B9;

    private XXTEA() { }

    #region Public Encryption Methods

    public static byte[]? Encrypt(byte[] data, byte[] key) =>
        Encrypt(data.AsSpan(), key.AsSpan());

    public static byte[]? Encrypt(ReadOnlySpan<byte> data, ReadOnlySpan<byte> key)
    {
        if (data.Length == 0)
            return [];

        Span<uint> k = stackalloc uint[4];
        FillKey(key, k);

        int n = ((data.Length & 3) == 0) ? (data.Length >> 2) : ((data.Length >> 2) + 1);
        int vLen = n + 1;
        uint[] rented = ArrayPool<uint>.Shared.Rent(vLen);
        try
        {
            Span<uint> v = rented.AsSpan(0, vLen);
            FillUInt32Span(data, v, includeLength: true);
            EncryptCore(v, k);
            return ToByteArray(v, includeLength: false);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(rented);
        }
    }

    public static byte[]? Encrypt(string data, byte[] key) =>
        Encrypt(utf8.GetBytes(data), key);

    public static byte[]? Encrypt(byte[] data, string key) =>
        Encrypt(data, utf8.GetBytes(key));

    public static byte[]? Encrypt(string data, string key) =>
        Encrypt(utf8.GetBytes(data), utf8.GetBytes(key));

    public static string? EncryptToBase64String(byte[] data, byte[] key)
    {
        var encrypted = Encrypt(data, key);
        return encrypted != null ? Convert.ToBase64String(encrypted) : null;
    }

    public static string? EncryptToBase64String(string data, byte[] key)
    {
        var encrypted = Encrypt(data, key);
        return encrypted != null ? Convert.ToBase64String(encrypted) : null;
    }

    public static string? EncryptToBase64String(byte[] data, string key)
    {
        var encrypted = Encrypt(data, key);
        return encrypted != null ? Convert.ToBase64String(encrypted) : null;
    }

    public static string? EncryptToBase64String(string data, string key)
    {
        var encrypted = Encrypt(data, key);
        return encrypted != null ? Convert.ToBase64String(encrypted) : null;
    }

    #endregion

    #region Public Decryption Methods

    public static byte[]? Decrypt(byte[] data, byte[] key) =>
        Decrypt(data.AsSpan(), key.AsSpan());

    public static byte[]? Decrypt(ReadOnlySpan<byte> data, ReadOnlySpan<byte> key)
    {
        if (data.Length == 0)
            return [];

        Span<uint> k = stackalloc uint[4];
        FillKey(key, k);

        int n = ((data.Length & 3) == 0) ? (data.Length >> 2) : ((data.Length >> 2) + 1);
        uint[] rented = ArrayPool<uint>.Shared.Rent(n);
        try
        {
            Span<uint> v = rented.AsSpan(0, n);
            FillUInt32Span(data, v, includeLength: false);
            DecryptCore(v, k);
            return ToByteArray(v, includeLength: true);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(rented);
        }
    }

    public static byte[]? Decrypt(byte[] data, string key) =>
        Decrypt(data, utf8.GetBytes(key));

    public static byte[]? DecryptBase64String(string data, byte[] key) =>
        Decrypt(Convert.FromBase64String(data), key);

    public static byte[]? DecryptBase64String(string data, string key) =>
        Decrypt(Convert.FromBase64String(data), key);

    public static string? DecryptToString(byte[] data, byte[] key)
    {
        var decrypted = Decrypt(data, key);
        return decrypted != null ? utf8.GetString(decrypted) : null;
    }

    public static string? DecryptToString(byte[] data, string key)
    {
        var decrypted = Decrypt(data, key);
        return decrypted != null ? utf8.GetString(decrypted) : null;
    }

    public static string? DecryptBase64StringToString(string data, byte[] key)
    {
        var decrypted = DecryptBase64String(data, key);
        return decrypted != null ? utf8.GetString(decrypted) : null;
    }

    public static string? DecryptBase64StringToString(string data, string key)
    {
        var decrypted = DecryptBase64String(data, key);
        return decrypted != null ? utf8.GetString(decrypted) : null;
    }

    #endregion

    #region Private Methods

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint MX(uint sum, uint y, uint z, int p, uint e, ReadOnlySpan<uint> k) =>
        (z >> 5 ^ y << 2) + (y >> 3 ^ z << 4) ^ (sum ^ y) + (k[(int)((uint)(p & 3) ^ e)] ^ z);

    private static void EncryptCore(Span<uint> v, ReadOnlySpan<uint> k)
    {
        int n = v.Length - 1;
        if (n < 1)
            return;

        uint z = v[n], y, sum = 0, e;
        int p, q = 6 + 52 / (n + 1);
        unchecked
        {
            while (0 < q--)
            {
                sum += Delta;
                e = sum >> 2 & 3;
                for (p = 0; p < n; p++)
                {
                    y = v[p + 1];
                    z = v[p] += MX(sum, y, z, p, e, k);
                }
                y = v[0];
                z = v[n] += MX(sum, y, z, p, e, k);
            }
        }
    }

    private static void DecryptCore(Span<uint> v, ReadOnlySpan<uint> k)
    {
        int n = v.Length - 1;
        if (n < 1)
            return;

        uint z, y = v[0], sum, e;
        int p, q = 6 + 52 / (n + 1);
        unchecked
        {
            sum = (uint)(q * Delta);
            while (sum != 0)
            {
                e = sum >> 2 & 3;
                for (p = n; p > 0; p--)
                {
                    z = v[p - 1];
                    y = v[p] -= MX(sum, y, z, p, e, k);
                }
                z = v[n];
                y = v[0] -= MX(sum, y, z, p, e, k);
                sum -= Delta;
            }
        }
    }

    private static void FillKey(ReadOnlySpan<byte> key, Span<uint> k)
    {
        Span<byte> fixedKey = stackalloc byte[16];
        fixedKey.Clear();
        key[..Math.Min(key.Length, 16)].CopyTo(fixedKey);

        k[0] = BinaryPrimitives.ReadUInt32LittleEndian(fixedKey[0..4]);
        k[1] = BinaryPrimitives.ReadUInt32LittleEndian(fixedKey[4..8]);
        k[2] = BinaryPrimitives.ReadUInt32LittleEndian(fixedKey[8..12]);
        k[3] = BinaryPrimitives.ReadUInt32LittleEndian(fixedKey[12..16]);
    }

    private static void FillUInt32Span(ReadOnlySpan<byte> data, Span<uint> result, bool includeLength)
    {
        result.Clear();
        int length = data.Length;
        if (includeLength)
            result[^1] = (uint)length;

        if (BitConverter.IsLittleEndian)
        {
            int fullWords = length >> 2;
            if (fullWords > 0)
            {
                MemoryMarshal.Cast<byte, uint>(data[..(fullWords << 2)]).CopyTo(result);
            }
            for (int i = fullWords << 2; i < length; i++)
            {
                result[i >> 2] |= (uint)data[i] << ((i & 3) << 3);
            }
        }
        else
        {
            for (int i = 0; i < length; i++)
            {
                result[i >> 2] |= (uint)data[i] << ((i & 3) << 3);
            }
        }
    }

    private static byte[]? ToByteArray(ReadOnlySpan<uint> data, bool includeLength)
    {
        int n = data.Length << 2;

        if (includeLength)
        {
            int m = (int)data[^1];
            n -= 4;
            if ((m < n - 3) || (m > n))
                return null;
            n = m;
        }

        byte[] result = GC.AllocateUninitializedArray<byte>(n);
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.AsBytes(data)[..n].CopyTo(result);
        }
        else
        {
            for (int i = 0; i < n; i++)
            {
                result[i] = (byte)(data[i >> 2] >> ((i & 3) << 3));
            }
        }

        return result;
    }

    #endregion
}
