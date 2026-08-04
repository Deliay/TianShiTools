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

    public static Stream DecodeToMp3(Stream wemStream, string fileName)
    {
        using var vgmReader = VgmStreamReader.Open(wemStream, fileName + ".wem", config: new VgmStreamConfig()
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