using BydTools.Utils.Extensions;
using BydTools.VFS;
using TianShiTools.Database.Api.Endfield.Resources.Streams;

namespace TianShiTools.Database.Api.Endfield.Resources;

public static class VfsExtensions
{
    extension(VfsBlock block)
    {
        public Stream OpenReadStream(FVFBlockFileInfo file)
        {
            return file.OpenReadStream(block.Dir, block.Info.version);
        }
    }
    
    extension(FVFBlockFileInfo file)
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

            return File.OpenRead(chkFilePath);
        }
        
        public Stream OpenReadStream(string path, int version)
        {
            if (file.bUseEncrypt)
            {
                return new VfsChachaDecryptStream(path, file, version);
            }
            return new VfsFilePassthroughStream(path, file);
        } 
    }
}
