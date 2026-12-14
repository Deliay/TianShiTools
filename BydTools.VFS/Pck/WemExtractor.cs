using System.Buffers;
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
    /// Decodes a WEM stream directly to MP3 into <paramref name="output"/> by streaming raw PCM16 blocks
    /// from <see cref="VgmStreamReader.Render"/> without buffering full PCM in memory.
    /// </summary>
    public static void DecodeTo(Stream wemStream, Stream output, LAMEPreset preset = LAMEPreset.VBR_100)
    {
        using var vgmReader = VgmStreamReader.Open(wemStream, "1.wem", config: VgmStreamConfig);
        var format = new WaveFormat(vgmReader.Format.SampleRate, vgmReader.Format.Channels);

        using var mp3Encoder = new LameMP3FileWriter(output, format, preset);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            while (!vgmReader.Done)
            {
                ReadOnlySpan<byte> pcm = vgmReader.Render();
                if (pcm.IsEmpty)
                    continue;

                if (pcm.Length > buffer.Length)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = ArrayPool<byte>.Shared.Rent(pcm.Length);
                }

                pcm.CopyTo(buffer);
                mp3Encoder.Write(buffer, 0, pcm.Length);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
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

    private static async Task<MemoryStream> BufferToMemoryStreamAsync(
        Stream source,
        CancellationToken cancellationToken
    )
    {
        if (source.CanSeek)
        {
            var remaining = source.Length - source.Position;
            if (remaining <= 0)
                return new MemoryStream([], writable: false);

            var buffer = new byte[remaining];
            await source.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
            return new MemoryStream(buffer, writable: false);
        }

        var ms = new MemoryStream();
        await source.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
        ms.Position = 0;
        return ms;
    }

    /// <summary>
    /// Asynchronously decodes a WEM stream directly to MP3 into <paramref name="output"/>.
    /// Non-<see cref="MemoryStream"/> inputs are buffered asynchronously into memory first
    /// to avoid synchronous native callbacks over network/range streams.
    /// </summary>
    public static async Task DecodeToAsync(
        Stream wemStream,
        Stream output,
        LAMEPreset preset = LAMEPreset.VBR_100,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (wemStream is MemoryStream)
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                DecodeTo(wemStream, output, preset);
            }, cancellationToken).ConfigureAwait(false);
            return;
        }

        using var buffered = await BufferToMemoryStreamAsync(wemStream, cancellationToken).ConfigureAwait(false);
        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecodeTo(buffered, output, preset);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously decodes a WEM stream to an in-memory MP3 stream positioned at 0.
    /// Non-<see cref="MemoryStream"/> inputs are buffered asynchronously into memory first
    /// to avoid synchronous native callbacks over network/range streams.
    /// </summary>
    public static async Task<MemoryStream> DecodeToAsync(
        Stream wemStream,
        LAMEPreset preset = LAMEPreset.VBR_100,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (wemStream is MemoryStream)
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var output = new MemoryStream();
                DecodeTo(wemStream, output, preset);
                output.Seek(0, SeekOrigin.Begin);
                return output;
            }, cancellationToken).ConfigureAwait(false);
        }

        using var buffered = await BufferToMemoryStreamAsync(wemStream, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = new MemoryStream();
            DecodeTo(buffered, output, preset);
            output.Seek(0, SeekOrigin.Begin);
            return output;
        }, cancellationToken).ConfigureAwait(false);
    }
}
