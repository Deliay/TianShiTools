using System.Runtime.InteropServices;
using System.Text.Json;
using BydTools.VFS.Wwise;
using FileFormat.Ogg;
using NAudio.Lame;
using NAudio.SoundFile;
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
        using var vgmReader = VgmStreamReader.Open(wemStream, "1.wem", config: new VgmStreamConfig()
        {
            ForceSampleFormat = VgmSampleFormat.Pcm16,
            IgnoreLoop = true,
        });
        var pcm = new MemoryStream();
        vgmReader.DecodeTo(pcm);

        pcm.Seek(0, SeekOrigin.Begin);

        var format = new WaveFormat(vgmReader.Format.SampleRate, vgmReader.Format.Channels);
        return new RawSourceWaveStream(pcm, format);
    }
    
    public static Stream DecodeTo(Stream wemStream, LAMEPreset preset = LAMEPreset.VBR_80)
    {
        using var wave = WemToPcmWav(wemStream);
        var output = new MemoryStream();
        var mp3Encoder = new LameMP3FileWriter(output, wave.WaveFormat, preset);
        
        wave.CopyTo(mp3Encoder);
        wave.Flush();
        mp3Encoder.Flush();
        
        output.Seek(0, SeekOrigin.Begin);
        return output;
    }
}
