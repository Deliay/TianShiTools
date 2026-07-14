using AnimeStudio;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using BydTools.VFS.SparkBuffer;
using SixLabors.ImageSharp;
using TianShiTools.AssetBundle.Vfs.Streams;
using TianShiTools.AssetBundle.Vfs.Visitor;

namespace TianShiTools.AssetBundle.Vfs;

public delegate Stream Extractor(in FVFBlockFileInfo file, VfsBlock block, AssetInfo asset);

public readonly record struct ExtractContext(string MimeType, string Ext, Extractor Extractor)
{
    private static readonly ExtractContext Texture2DAsWebP = new("image/webp", ".webp", VfsExtensions.ExtractTextureAsWebP);

    private static readonly IReadOnlyDictionary<string, ExtractContext> Extractors = new Dictionary<string, ExtractContext>()
    {
        { ".png", Texture2DAsWebP },
        { ".tga", Texture2DAsWebP },
    };
    
    public static IEnumerable<string> Extensions => Extractors.Keys;
    
    public static bool IsSupported(string fullPath) => Extractors.ContainsKey(Path.GetExtension(fullPath));

    public static bool TryGetValue(string fullPath, out ExtractContext context) =>
        Extractors.TryGetValue(Path.GetExtension(fullPath), out context);
}

public static class VfsExtensions
{
    extension(VfsBlock block)
    {
        private string GetTargetFilePath(in FVFBlockFileInfo file)
        {
            return block.GetTargetFilePath(file.FileSystemFileName);
        }
        public Stream OpenFileSystemReadStream(in FVFBlockFileInfo file)
        {
            return block.OpenFileSystemReadStream(file.FileSystemFileName);
        }
        
        public Stream OpenFileSystemReadStream(string fileName)
        {
            return File.OpenRead(block.GetTargetFilePath(fileName));
        }
        
        public Stream OpenVfsExtractStream(in FVFBlockFileInfo file)
        {
            return file.OpenReadStream(block);
        }

        public Stream OpenVfsFulfilledStream(in FVFBlockFileInfo file)
        {
            using var raw = file.OpenReadStream(block);
            var ms = new MemoryStream();
            raw.CopyTo(ms);
            ms.Seek(0, SeekOrigin.Begin);
            return ms;
        }

        public string ExtractAsSparkBuffer(in FVFBlockFileInfo file)
        {
            using var stream = block.OpenVfsFulfilledStream(file);
            return stream.DecryptSparkBuffer();
        }
    }

    extension(in FVFBlockFileInfo file)
    {
        public byte[] GetNonce(int version)
        {
            var nonce = new byte[VFSDefine.BLOCK_HEAD_LEN];
            Buffer.BlockCopy(BitConverter.GetBytes(version), 0, nonce, 0, sizeof(int));
            Buffer.BlockCopy(
                BitConverter.GetBytes(file.ivSeed),
                0,
                nonce,
                sizeof(int),
                sizeof(long)
            );

            return nonce;
        }

        public string FileSystemFileName =>
            $"{file.fileChunkMD5Name.ToHexStringLittleEndian()}{FVFBlockChunkInfo.FILE_EXTENSION}";
        
        public Stream OpenReadStream(VfsBlock block)
        {
            if (file.bUseEncrypt)
            {
                return new VfsChachaDecryptStream(block, file);
            }
            return new VfsFilePassthroughStream(block, file);
        }

        public FileReader OpenAbFileReader(VfsBlock block)
        {
            var stream = block.OpenVfsExtractStream(file);
            
            return new FileReader(file.fileName, stream);
        }

        public Stream Extract(VfsBlock block, AssetInfo assetInfo)
        {
            return ExtractContext.TryGetValue(assetInfo.Path, out var context) 
                ? context.Extractor(file, block, assetInfo) 
                : throw new NotSupportedException();
        }
        
        public Stream ExtractTextureAsWebP(VfsBlock block, AssetInfo assetInfo)
        {
            using var reader = file.OpenAbFileReader(block);
            var targetFileName = Path.GetFileNameWithoutExtension(assetInfo.Path);
            var textureVisitor = new TextureExportVisitor(texture => texture.Name == targetFileName);
            var textures = textureVisitor.LoadTextures(reader);

            var ms = new MemoryStream();

            foreach (var texture in textures) using(texture)
            {
                if (ms.Position != 0) continue;
                texture.Seek(0, SeekOrigin.Begin);
                texture.CopyTo(ms);
            }
            ms.Seek(0, SeekOrigin.Begin);
            return ms;
        }
    }
}
