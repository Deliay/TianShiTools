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

    private static RawSourceWaveStream WemToPcmWav(Stream wemStream)
    {
        using var vgmReader = VgmStreamReader.Open(wemStream, "1.wem", config: VgmStreamConfig);
        var pcm = new MemoryStream();
        vgmReader.DecodeTo(pcm);

        pcm.Seek(0, SeekOrigin.Begin);

        var format = new WaveFormat(vgmReader.Format.SampleRate, vgmReader.Format.Channels);
        var wave = new RawSourceWaveStream(pcm, format);
        wave.CurrentTime = TimeSpan.FromMilliseconds(0.5);

        return wave;
    }
    private static readonly VgmStreamConfig VgmStreamConfig = new()
    {
        ForceSampleFormat = VgmSampleFormat.Pcm16,
        IgnoreLoop = true,
    };
    
    public static Stream DecodeTo(Stream wemStream, LAMEPreset preset = LAMEPreset.VBR_100)
    {
        using var wave = WemToPcmWav(wemStream);
        var output = new MemoryStream();
        using var mp3Encoder = new LameMP3FileWriter(output, wave.WaveFormat, preset);
        
        wave.CopyTo(mp3Encoder);
        wave.Flush();
        mp3Encoder.Flush();
        
        output.Seek(0, SeekOrigin.Begin);
        return output;
    }
}
