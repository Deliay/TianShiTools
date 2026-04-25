using AnimeStudio;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using SixLabors.ImageSharp;
using TianShiTools.AssetBundle.Vfs.Streams;
using TianShiTools.AssetBundle.Vfs.Visitor;

namespace TianShiTools.AssetBundle.Vfs;

public static class VfsExtensions
{
    extension(VfsBlock block)
    {
        public Stream OpenReadStream(in FVFBlockFileInfo file)
        {
            return file.OpenReadStream(block.Dir, block.Info.version);
        }
        public Stream OpenFulfilledStream(in FVFBlockFileInfo file)
        {
            using var raw = file.OpenReadStream(block.Dir, block.Info.version);
            var ms = new MemoryStream();
            raw.CopyTo(ms);
            ms.Seek(0, SeekOrigin.Begin);
            return ms;
        }
    }

    extension(AssetInfo assetInfo)
    {
        public bool IsExtractSupported()
        {
            return Path.GetExtension(assetInfo.Path) switch
            {
                ".png" => true,
                _ => false
            };
        }
        public string GetMineType()
        {
            return Path.GetExtension(assetInfo.Path) switch
            {
                ".png" => "image/webp",
                _ => throw new NotSupportedException(),
            };
        }
        public string GetExtension()
        {
            return Path.GetExtension(assetInfo.Path) switch
            {
                ".png" => ".webp",
                _ => throw new NotSupportedException(),
            };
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

        public Stream OpenChkStream(string path)
        {
            var chkFileName = $"{file.fileChunkMD5Name.ToHexStringLittleEndian()}{FVFBlockChunkInfo.FILE_EXTENSION}";
            var chkFilePath = Path.Combine(path, chkFileName);
            var baseStream = File.OpenRead(chkFilePath);
            return baseStream;
        }
        
        public Stream OpenReadStream(string path, int version)
        {
            if (file.bUseEncrypt)
            {
                return new VfsChachaDecryptStream(path, file, version);
            }
            return new VfsFilePassthroughStream(path, file);
        }

        public FileReader OpenAbFileReader(VfsBlock block)
        {
            var stream = block.OpenReadStream(file);
            
            return new FileReader(file.fileName, stream);
        }

        public Stream Extract(VfsBlock block, AssetInfo assetInfo)
        {
            return Path.GetExtension(assetInfo.Path) switch
            {
                ".png" => file.ExtractTextureAsWebP(block, assetInfo),
                _ => throw new NotSupportedException()
            };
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
