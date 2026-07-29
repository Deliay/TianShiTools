using NAudio.Lame;
using NAudio.Wave;
using VgmSharp;

namespace BydTools.VFS.Pck;

public static class WemExtractor
{
    public static Stream DecodeToMp3(Span<byte> wem, string fileName)
    {
        using var rawStream = new MemoryStream();
        rawStream.Write(wem);
        rawStream.Position = 0;

        using var vgmReader = VgmStreamReader.Open(rawStream, fileName, config: new VgmStreamConfig()
        {
            ForceSampleFormat = VgmSampleFormat.Pcm16,
            IgnoreLoop = true,
        });
        var output = new MemoryStream();
        vgmReader.DecodeTo(output);
        
        var format = new WaveFormat(vgmReader.Format.SampleRate, vgmReader.Format.StreamBitrate, vgmReader.Format.Channels);
        using var wave = new RawSourceWaveStream(output, format);
        
        var mp3Output = new MemoryStream();
        using var mp3 = new LameMP3FileWriter(mp3Output, format, LAMEPreset.ABR_320);

        wave.CopyTo(mp3);
        mp3.Flush();
        return mp3Output;
    }
}
