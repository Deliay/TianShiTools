using System.Runtime.InteropServices;
using System.Text.Json;
using BydTools.VFS.Wwise;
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

    public static Stream DecodeToMp3(Span<byte> wem, string fileName)
    {
        using var rawStream = new MemoryStream();
        rawStream.Write(wem);
        rawStream.Position = 0;
        var codec = WemFormatReader.DetectCodec(wem);
        var info = WemFormatReader.Parse(wem);
        using var vgmReader = VgmStreamReader.Open(rawStream, fileName + ".wem", config: new VgmStreamConfig()
        {
            ForceSampleFormat = VgmSampleFormat.Pcm16,
            IgnoreLoop = true,
        });
        var output = new MemoryStream();
        vgmReader.DecodeTo(output);

        output.Seek(0, SeekOrigin.Begin);

        var format = new WaveFormat(vgmReader.Format.SampleRate, vgmReader.Format.Channels);
        using var wave = new RawSourceWaveStream(output, format);

        var mp3Output = new MemoryStream();
        using var mp3 = new LameMP3FileWriter(mp3Output, format, LAMEPreset.ABR_320);

        wave.CopyTo(mp3);
        mp3.Flush();

        mp3Output.Seek(0, SeekOrigin.Begin);
        return mp3Output;
    }
}