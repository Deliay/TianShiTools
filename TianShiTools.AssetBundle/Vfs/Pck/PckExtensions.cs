using System.Text;
using System.Text.Json.Serialization;
using BydTools.VFS;
using BydTools.VFS.Pck;
using TianShiTools.AssetBundle.Vfs.Streams;

namespace TianShiTools.AssetBundle.Vfs.Pck;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EntryType
{
    Bank,
    Wem,
    Plug,
    Unknown,
}
public static class PckExtensions
{
    extension(Stream stream)
    {
        public EntryType PeekPckEntryType()
        {
            Span<byte> magic = stackalloc byte[4];
            stream.ReadExactly(magic);
            stream.Seek(0, SeekOrigin.Begin);
            return Encoding.ASCII.GetString(magic) switch
            {
                "BKHD" => EntryType.Bank,
                "RIFF" or "RIFX" => EntryType.Wem,
                "PLUG" => EntryType.Plug,
                _ => EntryType.Unknown,
            };
        }
        
        public byte[] ReadFullPckEntry(int size)
        {
            using var reader = new BinaryReader(stream);
            return reader.ReadBytes(size);
        }
    }
    
    extension(VfsBlock block)
    {
        public Stream OpenPckFileStream(in FVFBlockFileInfo pckFile, PckFileEntry entry, bool decrypt)
        {
            return new VfsPckFileStream(block.OpenVfsExtractStream(in pckFile), entry, decrypt);
        }
        
        public async IAsyncEnumerable<(string, PckContent)> ParseAudioPckFromBlockAsync()
        {
            foreach (var file in block.Files.Where(f => f.EndsWith(".pck")))
            {
                if (!block.TryGetFile(file, out var fileInfo)) continue;

                List<PckContent> result = [];
                try
                {
                    await using var stream = block.OpenVfsExtractStream(in fileInfo);
                    await using var reader = new VfsPckReader(stream);
                    result.AddRange(reader.ReadPckContents());
                    // var parser = new PckParser(stream);
                    // result.Add(await parser.ParseAsync());
                }
                catch(Exception e)
                {
                    continue;
                }
                
                foreach (var pckContent in result)
                {
                    yield return (file, pckContent);
                }
                
            }
        }
    }
}