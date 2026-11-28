using System.Runtime.InteropServices;
using NAudio.Lame;
using NAudio.Wave;
using VgmSharp;

namespace BydTools.VFS.Pck;

public static class WemExtractor
{
    static WemExtractor()
    {
        // Prefer system-installed libvgmstream over the bundled (outdated) one
        NativeLibrary.SetDllImportResolver(
            typeof(VgmStreamReader).Assembly,
            (libraryName, assembly, searchPath) =>
            {
                if (libraryName != "vgmstream")
                    return IntPtr.Zero;

                if (NativeLibrary.TryLoad("/usr/lib/libvgmstream.so", assembly, DllImportSearchPath.System32,
                        out var handle))
                    return handle;

                return IntPtr.Zero;
            });
    }

    private static readonly VgmStreamConfig VgmStreamConfig = new()
    {
        ForceSampleFormat = VgmSampleFormat.Pcm16,
        IgnoreLoop = true,
    };

    /// <summary>
    /// Decodes a WEM stream directly to MP3 into <paramref name="output"/> without buffering full PCM in memory.
    /// </summary>
    public static void DecodeTo(Stream wemStream, Stream output, LAMEPreset preset = LAMEPreset.VBR_100)
    {
        using var vgmReader = VgmStreamReader.Open(wemStream, "1.wem", config: VgmStreamConfig);
        var format = new WaveFormat(vgmReader.Format.SampleRate, vgmReader.Format.Channels);

        // Preserve original 0.5ms lead-in skip aligned to blockAlign
        int blockAlign = format.BlockAlign;
        int skipBytes = (int)(format.AverageBytesPerSecond * 0.0005);
        if (blockAlign > 0)
            skipBytes -= skipBytes % blockAlign;

        using var mp3Encoder = new LameMP3FileWriter(output, format, preset);
        if (skipBytes > 0)
        {
            using var skipStream = new SkippingWriteStream(mp3Encoder, skipBytes);
            vgmReader.DecodeTo(skipStream);
            skipStream.Flush();
        }
        else
        {
            vgmReader.DecodeTo(mp3Encoder);
        }

        mp3Encoder.Flush();
    }

    /// <summary>
    /// Decodes a WEM stream to an in-memory MP3 stream positioned at 0.
    /// </summary>
    public static Stream DecodeTo(Stream wemStream, LAMEPreset preset = LAMEPreset.VBR_100)
    {
        var output = new MemoryStream();
        DecodeTo(wemStream, output, preset);
        output.Seek(0, SeekOrigin.Begin);
        return output;
    }

    /// <summary>
    /// Asynchronously decodes a WEM stream directly to MP3 into <paramref name="output"/>.
    /// </summary>
    public static Task DecodeToAsync(
        Stream wemStream,
        Stream output,
        LAMEPreset preset = LAMEPreset.VBR_100,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecodeTo(wemStream, output, preset);
        }, cancellationToken);
    }

    /// <summary>
    /// Asynchronously decodes a WEM stream to an in-memory MP3 stream positioned at 0.
    /// </summary>
    public static Task<MemoryStream> DecodeToAsync(
        Stream wemStream,
        LAMEPreset preset = LAMEPreset.VBR_100,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = new MemoryStream();
            DecodeTo(wemStream, output, preset);
            output.Seek(0, SeekOrigin.Begin);
            return output;
        }, cancellationToken);
    }

    /// <summary>
    /// Write-only pass-through stream that discards the first N bytes before forwarding writes to the inner stream.
    /// Eliminates intermediate PCM MemoryStream buffering.
    /// </summary>
    private sealed class SkippingWriteStream(Stream inner, int bytesToSkip) : Stream
    {
        private int _remainingSkip = bytesToSkip;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) =>
            Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (_remainingSkip > 0)
            {
                if (buffer.Length <= _remainingSkip)
                {
                    _remainingSkip -= buffer.Length;
                    return;
                }
                buffer = buffer[_remainingSkip..];
                _remainingSkip = 0;
            }
            inner.Write(buffer);
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
