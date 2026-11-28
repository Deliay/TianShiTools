using System.Buffers.Binary;

namespace BydTools.VFS.Wwise;

/// <summary>
/// Minimal WAV file writer for PCM16 interleaved audio.
/// </summary>
internal static class WavWriter
{
    public const int HeaderSize = 44;

    public static void WriteHeader(
        Span<byte> destination,
        int channels,
        int sampleRate,
        int bitsPerSample,
        int dataBytes
    )
    {
        int blockAlign = channels * (bitsPerSample / 8);
        int avgBytesPerSec = sampleRate * blockAlign;

        "RIFF"u8.CopyTo(destination[0..4]);
        BinaryPrimitives.WriteInt32LittleEndian(destination[4..8], 36 + dataBytes);
        "WAVE"u8.CopyTo(destination[8..12]);

        "fmt "u8.CopyTo(destination[12..16]);
        BinaryPrimitives.WriteInt32LittleEndian(destination[16..20], 16);
        BinaryPrimitives.WriteInt16LittleEndian(destination[20..22], 1);
        BinaryPrimitives.WriteInt16LittleEndian(destination[22..24], (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(destination[24..28], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(destination[28..32], avgBytesPerSec);
        BinaryPrimitives.WriteInt16LittleEndian(destination[32..34], (short)blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(destination[34..36], (short)bitsPerSample);

        "data"u8.CopyTo(destination[36..40]);
        BinaryPrimitives.WriteInt32LittleEndian(destination[40..44], dataBytes);
    }

    public static void WriteHeader(
        BinaryWriter w,
        int channels,
        int sampleRate,
        int bitsPerSample,
        int dataBytes
    )
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        WriteHeader(header, channels, sampleRate, bitsPerSample, dataBytes);
        w.Write(header);
    }

    /// <summary>
    /// Creates a complete WAV file from raw PCM data.
    /// </summary>
    public static void Write(
        string path,
        int channels,
        int sampleRate,
        int bitsPerSample,
        byte[] pcmData
    )
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        WriteHeader(header, channels, sampleRate, bitsPerSample, pcmData.Length);

        using var fs = File.Create(path);
        fs.Write(header);
        fs.Write(pcmData);
    }
}
