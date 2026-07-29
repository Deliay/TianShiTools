using BydTools.VFS.Pck;

namespace TianShiTools.AssetBundle.Vfs.Pck;

public static class PckExtensions
{
    extension(VfsBlock block)
    {
        public async IAsyncEnumerable<(string, PckContent)> ParseAudioPckFromBlockAsync()
        {
            foreach (var file in block.Files.Where(f => f.EndsWith(".pck")))
            {
                if (!block.TryGetFile(file, out var fileInfo)) continue;

                PckContent? result;
                try
                {
                    await using var stream = block.OpenVfsExtractStream(in fileInfo);

                    var parser = new PckParser(stream);
                    result = await parser.ParseAsync();
                }
                catch(Exception e)
                {
                    continue;
                }
                
                yield return (file, result);
            }
        }
    }
}