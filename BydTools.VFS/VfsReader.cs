using System.Buffers.Binary;
using BydTools.Utils.Crypto;
using BydTools.Utils.Extensions;

namespace BydTools.VFS;

/// <summary>
/// Shared low-level helpers for reading VFS blocks, chunks, and files.
/// Both VFSDumper and external consumers (e.g. PckCommand) use these
/// instead of duplicating the decrypt-and-parse logic.
/// </summary>
public static class VfsReader
{
    /// <summary>
    /// Decrypts and parses a BLC file for the given block type.
    /// Validates the parsed hash against the directory name.
    /// </summary>
    public static VFBlockMainInfo ReadBlockInfo(string vfsPath, EVFSBlockType blockType, byte[] key)
    {
        var blcPath = ResolveBlcPath(vfsPath, blockType);
        return DecryptBlc(blcPath, key);
    }

    /// <summary>
    /// Asynchronously decrypts and parses a BLC file for the given block type.
    /// </summary>
    public static Task<VFBlockMainInfo> ReadBlockInfoAsync(
        string vfsPath,
        EVFSBlockType blockType,
        ReadOnlyMemory<byte> key,
        CancellationToken cancellationToken = default
    )
    {
        var blcPath = ResolveBlcPath(vfsPath, blockType);
        return DecryptBlcAsync(blcPath, key, cancellationToken);
    }

    private static string ResolveBlcPath(string vfsPath, EVFSBlockType blockType)
    {
        if (!VFSDumper.BlockHashMap.TryGetValue(blockType, out var hashName))
            throw new InvalidOperationException($"No hash mapping for block type {blockType}");

        var blcPath = Path.Combine(vfsPath, hashName, hashName + ".blc");
        if (!File.Exists(blcPath))
            throw new FileNotFoundException($"BLC file not found for {blockType}", blcPath);

        return blcPath;
    }

    /// <summary>
    /// Decrypts and parses a BLC file by its direct path (for discovery/debug scenarios
    /// where the block type is not known in advance).
    /// </summary>
    public static VFBlockMainInfo DecryptBlc(string blcFilePath, byte[] key)
    {
        var blockFile = File.ReadAllBytes(blcFilePath);
        return DecryptBlcBuffer(blockFile, blcFilePath, key);
    }

    /// <summary>
    /// Asynchronously decrypts and parses a BLC file by its direct path.
    /// </summary>
    public static async Task<VFBlockMainInfo> DecryptBlcAsync(
        string blcFilePath,
        ReadOnlyMemory<byte> key,
        CancellationToken cancellationToken = default
    )
    {
        var blockFile = await File.ReadAllBytesAsync(blcFilePath, cancellationToken).ConfigureAwait(false);
        return DecryptBlcBuffer(blockFile, blcFilePath, key.Span);
    }

    private static VFBlockMainInfo DecryptBlcBuffer(
        byte[] blockFile,
        string blcFilePath,
        ReadOnlySpan<byte> key
    )
    {
        ReadOnlySpan<byte> nonce = blockFile.AsSpan(0, VFSDefine.BLOCK_HEAD_LEN);
        using var chacha = new CSChaCha20(key, nonce, 1);
        chacha.TransformInPlace(blockFile.AsSpan(VFSDefine.BLOCK_HEAD_LEN));

        var info = new VFBlockMainInfo(blockFile.AsSpan());

        var expectedHash = Path.GetFileNameWithoutExtension(blcFilePath.AsSpan());
        if (!info.groupCfgHashName.AsSpan().Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"BLC hash mismatch: parsed \"{info.groupCfgHashName}\", expected \"{expectedHash}\". "
                    + "The ChaCha20 key may be incorrect or outdated."
            );
        }

        return info;
    }

    /// <summary>
    /// Resolves the filesystem path for a chunk file, or null if it doesn't exist.
    /// </summary>
    public static string? ResolveChunkPath(
        string vfsPath,
        EVFSBlockType blockType,
        in FVFBlockChunkInfo chunk
    )
    {
        if (!VFSDumper.BlockHashMap.TryGetValue(blockType, out var hashName))
            return null;

        var chunkFileName =
            chunk.md5Name.ToHexStringLittleEndian() + FVFBlockChunkInfo.FILE_EXTENSION;
        var path = Path.Combine(vfsPath, hashName, chunkFileName);
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Reads (and optionally decrypts) a single file's data from an open chunk stream.
    /// </summary>
    public static byte[] ReadFileData(
        FileStream chunkFs,
        in FVFBlockFileInfo file,
        int version,
        byte[] key
    )
    {
        var data = GC.AllocateUninitializedArray<byte>((int)file.len);
        chunkFs.ReadExactly(data);

        if (file.bUseEncrypt)
        {
            Span<byte> nonce = stackalloc byte[VFSDefine.BLOCK_HEAD_LEN];
            WriteNonce(nonce, version, file.ivSeed);
            using var chacha = new CSChaCha20(key, nonce, 1);
            chacha.TransformInPlace(data);
        }

        return data;
    }

    /// <summary>
    /// Asynchronously reads (and optionally decrypts) a single file's data from an open chunk stream.
    /// </summary>
    public static async ValueTask<byte[]> ReadFileDataAsync(
        Stream chunkStream,
        FVFBlockFileInfo file,
        int version,
        ReadOnlyMemory<byte> key,
        CancellationToken cancellationToken = default
    )
    {
        var data = GC.AllocateUninitializedArray<byte>((int)file.len);
        await chunkStream.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);

        if (file.bUseEncrypt)
        {
            DecryptFileDataInPlace(data, version, file.ivSeed, key.Span);
        }

        return data;
    }

    private static void DecryptFileDataInPlace(
        Span<byte> data,
        int version,
        long ivSeed,
        ReadOnlySpan<byte> key
    )
    {
        Span<byte> nonce = stackalloc byte[VFSDefine.BLOCK_HEAD_LEN];
        WriteNonce(nonce, version, ivSeed);
        using var chacha = new CSChaCha20(key, nonce, 1);
        chacha.TransformInPlace(data);
    }

    /// <summary>
    /// Writes a 12-byte ChaCha20 nonce ([version LE 4B] + [iv LE 8B]) into <paramref name="destination"/> with zero allocations.
    /// </summary>
    public static void WriteNonce(Span<byte> destination, int version, long iv)
    {
        if (destination.Length < VFSDefine.BLOCK_HEAD_LEN)
            throw new ArgumentException($"Destination must be at least {VFSDefine.BLOCK_HEAD_LEN} bytes.", nameof(destination));

        BinaryPrimitives.WriteInt32LittleEndian(destination[..4], version);
        BinaryPrimitives.WriteInt64LittleEndian(destination.Slice(4, 8), iv);
    }

    public static byte[] GetNonce(int version, long iv)
    {
        byte[] nonce = new byte[VFSDefine.BLOCK_HEAD_LEN];
        WriteNonce(nonce, version, iv);
        return nonce;
    }
}
