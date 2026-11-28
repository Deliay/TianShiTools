/*
 * Copyright (c) 2015, 2018 Scott Bennett
 *           (c) 2018-2023 Kaarlo Räihä
 *
 * Permission to use, copy, modify, and distribute this software for any
 * purpose with or without fee is hereby granted, provided that the above
 * copyright notice and this permission notice appear in all copies.
 *
 * THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
 * WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
 * MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
 * ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
 * WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
 * ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
 * OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
 */

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace BydTools.Utils.Crypto;

/// <summary>
/// Chosen SIMD mode
/// </summary>
public enum SimdMode
{
    /// <summary>
    /// Autodetect
    /// </summary>
    AutoDetect = 0,

    /// <summary>
    /// 128 bit SIMD
    /// </summary>
    V128,

    /// <summary>
    /// 256 bit SIMD
    /// </summary>
    V256,

    /// <summary>
    /// 512 bit SIMD
    /// </summary>
    V512,

    /// <summary>
    /// No SIMD
    /// </summary>
    None,
}

/// <summary>
/// Class for ChaCha20 encryption / decryption
/// </summary>
public sealed class CSChaCha20 : IDisposable
{
    /// <summary>
    /// Only allowed key lenght in bytes
    /// </summary>
    public const int allowedKeyLength = 32;

    /// <summary>
    /// Only allowed nonce lenght in bytes
    /// </summary>
    public const int allowedNonceLength = 12;

    /// <summary>
    /// How many bytes are processed per loop
    /// </summary>
    public const int processBytesAtTime = 64;

    private const int stateLength = 16;

    private static readonly SimdMode DefaultSimdMode = DetectSimdMode();

    /// <summary>
    /// The ChaCha20 state (aka "context")
    /// </summary>
    private readonly uint[] state = new uint[stateLength];

    /// <summary>
    /// Determines if the objects in this class have been disposed of. Set to true by the Dispose() method.
    /// </summary>
    private bool isDisposed = false;

    public CSChaCha20(byte[] key, byte[] nonce, uint counter)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(nonce);
        KeySetup(key.AsSpan());
        IvSetup(nonce.AsSpan(), counter);
    }

    public CSChaCha20(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, uint counter)
    {
        KeySetup(key);
        IvSetup(nonce, counter);
    }

    /// <summary>
    /// The ChaCha20 state (aka "context"). Read-Only.
    /// </summary>
    public uint[] State => state;

    // "expand 32-byte k" in little-endian uint32 constants
    private const uint Sigma0 = 0x61707865;
    private const uint Sigma1 = 0x3320646E;
    private const uint Sigma2 = 0x79622D32;
    private const uint Sigma3 = 0x6B206574;

    private void KeySetup(ReadOnlySpan<byte> key)
    {
        if (key.Length != allowedKeyLength)
        {
            throw new ArgumentException(
                $"Key length must be {allowedKeyLength}. Actual: {key.Length}"
            );
        }

        state[0] = Sigma0;
        state[1] = Sigma1;
        state[2] = Sigma2;
        state[3] = Sigma3;

        state[4] = BinaryPrimitives.ReadUInt32LittleEndian(key[0..4]);
        state[5] = BinaryPrimitives.ReadUInt32LittleEndian(key[4..8]);
        state[6] = BinaryPrimitives.ReadUInt32LittleEndian(key[8..12]);
        state[7] = BinaryPrimitives.ReadUInt32LittleEndian(key[12..16]);
        state[8] = BinaryPrimitives.ReadUInt32LittleEndian(key[16..20]);
        state[9] = BinaryPrimitives.ReadUInt32LittleEndian(key[20..24]);
        state[10] = BinaryPrimitives.ReadUInt32LittleEndian(key[24..28]);
        state[11] = BinaryPrimitives.ReadUInt32LittleEndian(key[28..32]);
    }

    private void IvSetup(ReadOnlySpan<byte> nonce, uint counter)
    {
        if (nonce.Length != allowedNonceLength)
        {
            Dispose();
            throw new ArgumentException(
                $"Nonce length must be {allowedNonceLength}. Actual: {nonce.Length}"
            );
        }

        state[12] = counter;
        state[13] = BinaryPrimitives.ReadUInt32LittleEndian(nonce[0..4]);
        state[14] = BinaryPrimitives.ReadUInt32LittleEndian(nonce[4..8]);
        state[15] = BinaryPrimitives.ReadUInt32LittleEndian(nonce[8..12]);
    }

    /// <summary>
    /// Sets the 32-bit block counter (state[12]) for random-access seeking.
    /// </summary>
    public void SetCounter(uint counter)
    {
        ObjectDisposedException.ThrowIf(isDisposed, this);
        state[12] = counter;
    }

    /// <summary>
    /// Generates a single 64-byte ChaCha20 keystream block into <paramref name="output"/>
    /// and advances the block counter by 1. Zero heap allocations.
    /// </summary>
    public void GenerateKeystreamBlock(Span<byte> output)
    {
        ObjectDisposedException.ThrowIf(isDisposed, this);
        if (output.Length < processBytesAtTime)
            throw new ArgumentException($"Output span must be at least {processBytesAtTime} bytes.", nameof(output));

        Span<uint> x = stackalloc uint[stateLength];
        UpdateStateAndGenerateKeystream(state, x, output);
    }

    /// <summary>
    /// Encrypts or decrypts <paramref name="input"/> into <paramref name="output"/> with zero heap allocations.
    /// Supports in-place operation when <paramref name="input"/> and <paramref name="output"/> refer to the same buffer.
    /// </summary>
    public void Transform(
        ReadOnlySpan<byte> input,
        Span<byte> output,
        SimdMode simdMode = SimdMode.AutoDetect
    )
    {
        if (output.Length < input.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(output),
                $"Output span should be able to take at least {input.Length} bytes"
            );
        }

        if (simdMode == SimdMode.AutoDetect)
            simdMode = DefaultSimdMode;

        WorkSpan(output, input, simdMode);
    }

    /// <summary>
    /// Encrypts or decrypts <paramref name="buffer"/> in-place with zero heap allocations.
    /// </summary>
    public void TransformInPlace(Span<byte> buffer, SimdMode simdMode = SimdMode.AutoDetect)
    {
        if (simdMode == SimdMode.AutoDetect)
            simdMode = DefaultSimdMode;

        WorkSpan(buffer, buffer, simdMode);
    }

    private static SimdMode DetectSimdMode()
    {
        if (Vector512.IsHardwareAccelerated)
            return SimdMode.V512;
        if (Vector256.IsHardwareAccelerated)
            return SimdMode.V256;
        if (Vector128.IsHardwareAccelerated)
            return SimdMode.V128;
        return SimdMode.None;
    }

    #region Encryption methods

    public void EncryptBytes(
        byte[] output,
        byte[] input,
        int numBytes,
        SimdMode simdMode = SimdMode.AutoDetect
    )
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(input);

        if (numBytes < 0 || numBytes > input.Length)
            throw new ArgumentOutOfRangeException(nameof(numBytes), "The number of bytes to read must be between [0..input.Length]");
        if (output.Length < numBytes)
            throw new ArgumentOutOfRangeException(nameof(output), $"Output byte array should be able to take at least {numBytes}");

        Transform(input.AsSpan(0, numBytes), output.AsSpan(0, numBytes), simdMode);
    }

    public void EncryptStream(
        Stream output,
        Stream input,
        int howManyBytesToProcessAtTime = 1024,
        SimdMode simdMode = SimdMode.AutoDetect
    )
    {
        if (simdMode == SimdMode.AutoDetect)
            simdMode = DefaultSimdMode;

        WorkStreams(output, input, simdMode, howManyBytesToProcessAtTime);
    }

    public Task EncryptStreamAsync(
        Stream output,
        Stream input,
        int howManyBytesToProcessAtTime = 1024,
        SimdMode simdMode = SimdMode.AutoDetect,
        CancellationToken cancellationToken = default
    )
    {
        if (simdMode == SimdMode.AutoDetect)
            simdMode = DefaultSimdMode;

        return WorkStreamsAsync(output, input, simdMode, howManyBytesToProcessAtTime, cancellationToken);
    }

    public void EncryptBytes(byte[] output, byte[] input, SimdMode simdMode = SimdMode.AutoDetect)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(input);
        Transform(input.AsSpan(), output.AsSpan(), simdMode);
    }

    public byte[] EncryptBytes(byte[] input, int numBytes, SimdMode simdMode = SimdMode.AutoDetect)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (numBytes < 0 || numBytes > input.Length)
            throw new ArgumentOutOfRangeException(nameof(numBytes), "The number of bytes to read must be between [0..input.Length]");

        byte[] returnArray = GC.AllocateUninitializedArray<byte>(numBytes);
        Transform(input.AsSpan(0, numBytes), returnArray, simdMode);
        return returnArray;
    }

    public byte[] EncryptBytes(byte[] input, SimdMode simdMode = SimdMode.AutoDetect)
    {
        ArgumentNullException.ThrowIfNull(input);
        byte[] returnArray = GC.AllocateUninitializedArray<byte>(input.Length);
        Transform(input.AsSpan(), returnArray, simdMode);
        return returnArray;
    }

    public byte[] EncryptString(string input, SimdMode simdMode = SimdMode.AutoDetect)
    {
        ArgumentNullException.ThrowIfNull(input);
        byte[] utf8Bytes = System.Text.Encoding.UTF8.GetBytes(input);
        TransformInPlace(utf8Bytes, simdMode);
        return utf8Bytes;
    }

    #endregion

    #region Decryption methods

    public void DecryptBytes(
        byte[] output,
        byte[] input,
        int numBytes,
        SimdMode simdMode = SimdMode.AutoDetect
    )
    {
        EncryptBytes(output, input, numBytes, simdMode);
    }

    public void DecryptStream(
        Stream output,
        Stream input,
        int howManyBytesToProcessAtTime = 1024,
        SimdMode simdMode = SimdMode.AutoDetect
    )
    {
        EncryptStream(output, input, howManyBytesToProcessAtTime, simdMode);
    }

    public Task DecryptStreamAsync(
        Stream output,
        Stream input,
        int howManyBytesToProcessAtTime = 1024,
        SimdMode simdMode = SimdMode.AutoDetect,
        CancellationToken cancellationToken = default
    )
    {
        return EncryptStreamAsync(output, input, howManyBytesToProcessAtTime, simdMode, cancellationToken);
    }

    public void DecryptBytes(byte[] output, byte[] input, SimdMode simdMode = SimdMode.AutoDetect)
    {
        EncryptBytes(output, input, simdMode);
    }

    public byte[] DecryptBytes(byte[] input, int numBytes, SimdMode simdMode = SimdMode.AutoDetect)
    {
        return EncryptBytes(input, numBytes, simdMode);
    }

    public byte[] DecryptBytes(byte[] input, SimdMode simdMode = SimdMode.AutoDetect)
    {
        return EncryptBytes(input, simdMode);
    }

    public string DecryptUTF8ByteArray(byte[] input, SimdMode simdMode = SimdMode.AutoDetect)
    {
        ArgumentNullException.ThrowIfNull(input);
        byte[] rented = ArrayPool<byte>.Shared.Rent(input.Length);
        try
        {
            Span<byte> dest = rented.AsSpan(0, input.Length);
            Transform(input, dest, simdMode);
            return System.Text.Encoding.UTF8.GetString(dest);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    #endregion

    private void WorkStreams(
        Stream output,
        Stream input,
        SimdMode simdMode,
        int howManyBytesToProcessAtTime = 1024
    )
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(howManyBytesToProcessAtTime);
        try
        {
            int readBytes;
            while ((readBytes = input.Read(buffer, 0, howManyBytesToProcessAtTime)) > 0)
            {
                Span<byte> slice = buffer.AsSpan(0, readBytes);
                WorkSpan(slice, slice, simdMode);
                output.Write(slice);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task WorkStreamsAsync(
        Stream output,
        Stream input,
        SimdMode simdMode,
        int howManyBytesToProcessAtTime = 1024,
        CancellationToken cancellationToken = default
    )
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(howManyBytesToProcessAtTime);
        try
        {
            Memory<byte> mem = buffer.AsMemory(0, howManyBytesToProcessAtTime);
            int readBytes;
            while ((readBytes = await input.ReadAsync(mem, cancellationToken).ConfigureAwait(false)) > 0)
            {
                Span<byte> slice = buffer.AsSpan(0, readBytes);
                WorkSpan(slice, slice, simdMode);
                await output.WriteAsync(buffer.AsMemory(0, readBytes), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private void WorkSpan(Span<byte> output, ReadOnlySpan<byte> input, SimdMode simdMode)
    {
        if (isDisposed)
            throw new ObjectDisposedException("state", "The ChaCha state has been disposed");

        int numBytes = input.Length;
        if (numBytes == 0)
            return;

        Span<uint> x = stackalloc uint[stateLength];
        Span<byte> tmp = stackalloc byte[processBytesAtTime];
        int offset = 0;

        int howManyFullLoops = numBytes / processBytesAtTime;
        int tailByteCount = numBytes - howManyFullLoops * processBytesAtTime;

        ref byte inRef = ref MemoryMarshal.GetReference(input);
        ref byte outRef = ref MemoryMarshal.GetReference(output);
        ref byte tmpRef = ref MemoryMarshal.GetReference(tmp);

        for (int loop = 0; loop < howManyFullLoops; loop++)
        {
            UpdateStateAndGenerateKeystream(state, x, tmp);

            if (simdMode == SimdMode.V512)
            {
                Vector512<byte> inputV = Vector512.LoadUnsafe(ref inRef, (nuint)offset);
                Vector512<byte> tmpV = Vector512.LoadUnsafe(ref tmpRef);
                (inputV ^ tmpV).StoreUnsafe(ref outRef, (nuint)offset);
            }
            else if (simdMode == SimdMode.V256)
            {
                Vector256<byte> inputV0 = Vector256.LoadUnsafe(ref inRef, (nuint)offset);
                Vector256<byte> tmpV0 = Vector256.LoadUnsafe(ref tmpRef);
                (inputV0 ^ tmpV0).StoreUnsafe(ref outRef, (nuint)offset);

                Vector256<byte> inputV1 = Vector256.LoadUnsafe(ref inRef, (nuint)(offset + 32));
                Vector256<byte> tmpV1 = Vector256.LoadUnsafe(ref tmpRef, 32);
                (inputV1 ^ tmpV1).StoreUnsafe(ref outRef, (nuint)(offset + 32));
            }
            else if (simdMode == SimdMode.V128)
            {
                for (nuint j = 0; j < 64; j += 16)
                {
                    Vector128<byte> inputV = Vector128.LoadUnsafe(ref inRef, (nuint)offset + j);
                    Vector128<byte> tmpV = Vector128.LoadUnsafe(ref tmpRef, j);
                    (inputV ^ tmpV).StoreUnsafe(ref outRef, (nuint)offset + j);
                }
            }
            else
            {
                for (int i = 0; i < processBytesAtTime; i += 4)
                {
                    int start = i + offset;
                    output[start] = (byte)(input[start] ^ tmp[i]);
                    output[start + 1] = (byte)(input[start + 1] ^ tmp[i + 1]);
                    output[start + 2] = (byte)(input[start + 2] ^ tmp[i + 2]);
                    output[start + 3] = (byte)(input[start + 3] ^ tmp[i + 3]);
                }
            }

            offset += processBytesAtTime;
        }

        if (tailByteCount > 0)
        {
            UpdateStateAndGenerateKeystream(state, x, tmp);

            for (int i = 0; i < tailByteCount; i++)
            {
                output[i + offset] = (byte)(input[i + offset] ^ tmp[i]);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UpdateStateAndGenerateKeystream(
        uint[] stateToModify,
        Span<uint> x,
        Span<byte> temporaryBuffer
    )
    {
        stateToModify.AsSpan().CopyTo(x);

        for (int i = 0; i < 10; i++)
        {
            QuarterRound(x, 0, 4, 8, 12);
            QuarterRound(x, 1, 5, 9, 13);
            QuarterRound(x, 2, 6, 10, 14);
            QuarterRound(x, 3, 7, 11, 15);

            QuarterRound(x, 0, 5, 10, 15);
            QuarterRound(x, 1, 6, 11, 12);
            QuarterRound(x, 2, 7, 8, 13);
            QuarterRound(x, 3, 4, 9, 14);
        }

        for (int i = 0; i < stateLength; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(
                temporaryBuffer.Slice(4 * i, 4),
                unchecked(x[i] + stateToModify[i])
            );
        }

        stateToModify[12] = unchecked(stateToModify[12] + 1);
        if (stateToModify[12] == 0)
        {
            /* Stopping at 2^70 bytes per nonce is the user's responsibility */
            stateToModify[13] = unchecked(stateToModify[13] + 1);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void QuarterRound(Span<uint> x, int a, int b, int c, int d)
    {
        unchecked
        {
            x[a] += x[b];
            x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 16);

            x[c] += x[d];
            x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 12);

            x[a] += x[b];
            x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 8);

            x[c] += x[d];
            x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 7);
        }
    }

    public void Dispose()
    {
        if (!isDisposed)
        {
            Array.Clear(state, 0, stateLength);
            isDisposed = true;
        }
    }
}

/// <summary>
/// Utilities that are used during compression
/// </summary>
public static class Util
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Rotate(uint v, int c) => BitOperations.RotateLeft(v, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint XOr(uint v, uint w) => unchecked(v ^ w);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Add(uint v, uint w) => unchecked(v + w);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint AddOne(uint v) => unchecked(v + 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint U8To32Little(byte[] p, int inputOffset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(inputOffset, 4));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ToBytes(byte[] output, uint input, int outputOffset) =>
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(outputOffset, 4), input);
}
