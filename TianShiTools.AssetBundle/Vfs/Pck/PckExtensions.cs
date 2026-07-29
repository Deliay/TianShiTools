using BydTools.VFS.Pck;

namespace TianShiTools.AssetBundle.Vfs.Pck;

public static class PckExtensions
{
    extension(VfsBlock block)
    {
        public async IAsyncEnumerable<PckContent> ParseFromBlock()
        {
            foreach (var file in block.Files.Where(f => f.EndsWith(".pck")))
            {
                if (!block.TryGetFile(file, out var fileInfo)) continue;

                await using var stream = block.OpenVfsExtractStream(in fileInfo);

                var parser = new PckParser(stream);
                
                yield return await parser.ParseAsync();
            }
        }
    }
}