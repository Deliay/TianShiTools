using System.Collections.Frozen;
using System.Text.Json;
using BydTools.Utils.Crypto;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using BydTools.VFS.SparkBuffer;
using TianShiTools.AssetBundle.Unity;
using TianShiTools.AssetBundle.Video;
using TianShiTools.AssetBundle.Vfs.Streams;

namespace TianShiTools.AssetBundle.Vfs;

public delegate Stream Extractor(in FVFBlockFileInfo file, VfsBlock block, AssetInfo asset);
public delegate Task<Stream> AsyncExtractor(in FVFBlockFileInfo file, VfsBlock block, AssetInfo asset, CancellationToken cancellationToken);

public readonly record struct ExtractContext(string MimeType, string Ext, Extractor Extractor)
{
    public AsyncExtractor? AsyncExtractor { get; init; }

    private static readonly ExtractContext Texture2DAsWebP = new("image/webp", ".webp", VfsExtensions.ExtractTextureAsWebP)
    {
        AsyncExtractor = VfsExtensions.ExtractTextureAsWebPAsync,
    };

    private static readonly FrozenDictionary<string, ExtractContext> Extractors = new Dictionary<string, ExtractContext>(StringComparer.OrdinalIgnoreCase)
    {
        { ".png", Texture2DAsWebP },
        { ".tga", Texture2DAsWebP },
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<string> Extensions => Extractors.Keys;

    public static bool IsSupported(string fullPath) => IsSupported(fullPath.AsSpan());

    public static bool IsSupported(ReadOnlySpan<char> fullPath) =>
        Extractors.GetAlternateLookup<ReadOnlySpan<char>>().ContainsKey(Path.GetExtension(fullPath));

    public static bool TryGetValue(string fullPath, out ExtractContext context) =>
        TryGetValue(fullPath.AsSpan(), out context);

    public static bool TryGetValue(ReadOnlySpan<char> fullPath, out ExtractContext context) =>
        Extractors.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(Path.GetExtension(fullPath), out context);

    public Task<Stream> InvokeAsync(in FVFBlockFileInfo file, VfsBlock block, AssetInfo asset, CancellationToken cancellationToken = default) =>
        AsyncExtractor is not null
            ? AsyncExtractor(in file, block, asset, cancellationToken)
            : Task.FromResult(Extractor(in file, block, asset));
}

public static class VfsExtensions
{
    private static async Task<byte[]> ReadVfsBytesCoreAsync(Stream raw, int length, CancellationToken cancellationToken)
    {
        await using (raw.ConfigureAwait(false))
        {
            var buffer = new byte[length];
            await raw.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer;
        }
    }

    private static async Task<MemoryStream> OpenVfsFulfilledStreamCoreAsync(Stream raw, int length, CancellationToken cancellationToken)
    {
        var buffer = await ReadVfsBytesCoreAsync(raw, length, cancellationToken).ConfigureAwait(false);
        return new MemoryStream(buffer, writable: false);
    }

    private static async Task<string> ExtractAsSparkBufferCoreAsync(Stream stream, CancellationToken cancellationToken)
    {
        await using (stream.ConfigureAwait(false))
        {
            return await stream.DecryptSparkBufferAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<byte[]> ExtractAsSparkBufferUtf8CoreAsync(Stream stream, CancellationToken cancellationToken)
    {
        await using (stream.ConfigureAwait(false))
        {
            return await stream.DecryptSparkBufferToUtf8Async(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<byte[]> ExtractAsSparkBufferUtf8CoreAsync(Stream stream, JsonWriterOptions writerOptions, CancellationToken cancellationToken)
    {
        await using (stream.ConfigureAwait(false))
        {
            return await stream.DecryptSparkBufferToUtf8Async(writerOptions, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task ExtractAsSparkBufferToStreamCoreAsync(Stream stream, Stream output, CancellationToken cancellationToken)
    {
        await using (stream.ConfigureAwait(false))
        {
            await stream.DecryptSparkBufferToStreamAsync(output, cancellationToken).ConfigureAwait(false);
        }
    }

    private const long VideoMemoryStreamThreshold = 4 * 1024 * 1024;

    private static async Task<Stream> OpenSequentialVfsStreamCoreAsync(
        VfsBlock block,
        FVFBlockFileInfo file,
        CancellationToken cancellationToken)
    {
        if (!file.bUseEncrypt && block.FileSource is { } fileSource)
        {
            var seq = await fileSource
                .TryOpenSequentialSliceAsync(block.BlockHash, file.FileSystemFileName, file.offset, file.len, cancellationToken)
                .ConfigureAwait(false);
            if (seq is not null)
                return seq;
        }

        return block.OpenVfsExtractStream(in file);
    }

    private static async Task<Stream> ExtractVideoAsWebMCoreAsync(
        VfsBlock block,
        FVFBlockFileInfo file,
        CancellationToken cancellationToken)
    {
        var usmStream = await OpenSequentialVfsStreamCoreAsync(block, file, cancellationToken).ConfigureAwait(false);
        Stream output = file.len is > 0 and <= VideoMemoryStreamThreshold
            ? new MemoryStream((int)file.len)
            : new FileStream(
                Path.Combine(Path.GetTempPath(), $"tianshi-video-{Guid.NewGuid():N}.webm"),
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None,
                bufferSize: 64 * 1024,
                options: FileOptions.Asynchronous | FileOptions.DeleteOnClose);

        try
        {
            await using (usmStream.ConfigureAwait(false))
            {
                await IvfWebmMuxer.MuxFromUsmAsync(usmStream, output, cancellationToken).ConfigureAwait(false);
            }

            output.Position = 0;
            return output;
        }
        catch
        {
            await output.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task StreamVideoAsWebMCoreAsync(
        VfsBlock block,
        FVFBlockFileInfo file,
        Stream destination,
        CancellationToken cancellationToken)
    {
        await using var usmStream = await OpenSequentialVfsStreamCoreAsync(block, file, cancellationToken)
            .ConfigureAwait(false);
        await IvfWebmMuxer.MuxFromUsmAsync(usmStream, destination, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Stream> ExtractTextureAsWebPCoreAsync(
        Stream bundleStream,
        string fileName,
        AssetInfo assetInfo,
        CancellationToken cancellationToken)
    {
        await using (bundleStream.ConfigureAwait(false))
        {
            using var bundle = await UnityBundle.OpenAsync(bundleStream, fileName, cancellationToken).ConfigureAwait(false);

            var targetFileName = Path.GetFileNameWithoutExtension(assetInfo.Path);
            var texture = bundle.FindTexture(targetFileName);
            return texture is null
                ? new MemoryStream()
                : await Texture2DConverter.ConvertToWebPAsync(texture, bundle, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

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
            if (block.FileSource is { } fileSource)
            {
                return fileSource.OpenReadStream(block.BlockHash, fileName);
            }

            return new FileStream(
                block.GetTargetFilePath(fileName),
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 65536,
                options: FileOptions.Asynchronous | FileOptions.SequentialScan);
        }

        public Stream? TryOpenFileSystemSliceStream(in FVFBlockFileInfo file)
        {
            return block.FileSource?.TryOpenReadSlice(block.BlockHash, file.FileSystemFileName, file.offset, file.len);
        }

        public Stream OpenVfsExtractStream(in FVFBlockFileInfo file)
        {
            return file.OpenReadStream(block);
        }

        public Stream OpenVfsFulfilledStream(in FVFBlockFileInfo file)
        {
            using var raw = file.OpenReadStream(block);
            var buffer = new byte[file.len];
            raw.ReadExactly(buffer);
            return new MemoryStream(buffer, writable: false);
        }

        public Task<MemoryStream> OpenVfsFulfilledStreamAsync(in FVFBlockFileInfo file, CancellationToken cancellationToken = default)
        {
            return OpenVfsFulfilledStreamCoreAsync(file.OpenReadStream(block), (int)file.len, cancellationToken);
        }

        public Task<byte[]> ReadVfsBytesAsync(in FVFBlockFileInfo file, CancellationToken cancellationToken = default)
        {
            return ReadVfsBytesCoreAsync(file.OpenReadStream(block), (int)file.len, cancellationToken);
        }

        public string ExtractAsSparkBuffer(in FVFBlockFileInfo file)
        {
            using var stream = block.OpenVfsFulfilledStream(file);
            return stream.DecryptSparkBuffer();
        }

        public Task<string> ExtractAsSparkBufferAsync(in FVFBlockFileInfo file, CancellationToken cancellationToken = default)
        {
            return ExtractAsSparkBufferCoreAsync(block.OpenVfsExtractStream(in file), cancellationToken);
        }

        public Task<byte[]> ExtractAsSparkBufferUtf8Async(in FVFBlockFileInfo file, CancellationToken cancellationToken = default)
        {
            return ExtractAsSparkBufferUtf8CoreAsync(block.OpenVfsExtractStream(in file), cancellationToken);
        }

        public Task<byte[]> ExtractAsSparkBufferUtf8Async(in FVFBlockFileInfo file, JsonWriterOptions writerOptions, CancellationToken cancellationToken = default)
        {
            return ExtractAsSparkBufferUtf8CoreAsync(block.OpenVfsExtractStream(in file), writerOptions, cancellationToken);
        }

        public Task ExtractAsSparkBufferToStreamAsync(in FVFBlockFileInfo file, Stream output, CancellationToken cancellationToken = default)
        {
            return ExtractAsSparkBufferToStreamCoreAsync(block.OpenVfsExtractStream(in file), output, cancellationToken);
        }

        /// <summary>
        /// Decrypts and unpacks a SparkBuffer table directly from an already-downloaded full <c>.chk</c> buffer
        /// without performing any additional I/O or HTTP Range requests.
        /// </summary>
        public Task<byte[]> ExtractAsSparkBufferUtf8FromChunkAsync(
            byte[] chunkBytes,
            in FVFBlockFileInfo file,
            JsonWriterOptions writerOptions = default,
            CancellationToken cancellationToken = default)
        {
            var offset = checked((int)file.offset);
            var length = checked((int)file.len);
            MemoryStream rawStream;

            if (file.bUseEncrypt)
            {
                var decrypted = new byte[length];
                Buffer.BlockCopy(chunkBytes, offset, decrypted, 0, length);
                Span<byte> nonce = stackalloc byte[VFSDefine.BLOCK_HEAD_LEN];
                VfsReader.WriteNonce(nonce, block.Info.version, file.ivSeed);
                using var chaCha20 = new CSChaCha20(VFSDefine.DefaultChaChaKey.AsSpan(), nonce, 1);
                chaCha20.DecryptBytes(decrypted, decrypted, length);
                rawStream = new MemoryStream(decrypted, writable: false);
            }
            else
            {
                rawStream = new MemoryStream(chunkBytes, offset, length, writable: false);
            }

            return ExtractAsSparkBufferUtf8CoreAsync(rawStream, writerOptions, cancellationToken);
        }
    }

    extension(in FVFBlockFileInfo file)
    {
        public byte[] GetNonce(int version)
        {
            var nonce = new byte[VFSDefine.BLOCK_HEAD_LEN];
            VfsReader.WriteNonce(nonce, version, file.ivSeed);
            return nonce;
        }

        public void WriteNonce(Span<byte> destination, int version)
        {
            VfsReader.WriteNonce(destination, version, file.ivSeed);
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

        public Stream Extract(VfsBlock block, AssetInfo assetInfo)
        {
            return ExtractContext.TryGetValue(assetInfo.Path, out var context)
                ? context.Extractor(file, block, assetInfo)
                : throw new NotSupportedException();
        }

        public Task<Stream> ExtractAsync(VfsBlock block, AssetInfo assetInfo, CancellationToken cancellationToken = default)
        {
            return ExtractContext.TryGetValue(assetInfo.Path, out var context)
                ? context.InvokeAsync(in file, block, assetInfo, cancellationToken)
                : throw new NotSupportedException();
        }

        public Stream ExtractTextureAsWebP(VfsBlock block, AssetInfo assetInfo)
        {
            using var bundleStream = block.OpenVfsExtractStream(file);
            using var bundle = UnityBundle.Open(bundleStream, file.fileName);

            var targetFileName = Path.GetFileNameWithoutExtension(assetInfo.Path);
            var texture = bundle.FindTexture(targetFileName);
            return texture is null
                ? new MemoryStream()
                : Texture2DConverter.ConvertToWebP(texture, bundle);
        }

        public Task<Stream> ExtractTextureAsWebPAsync(VfsBlock block, AssetInfo assetInfo, CancellationToken cancellationToken = default)
        {
            return ExtractTextureAsWebPCoreAsync(block.OpenVfsExtractStream(in file), file.fileName, assetInfo, cancellationToken);
        }

        public Task<Stream> ExtractVideoAsWebMAsync(VfsBlock block, CancellationToken cancellationToken = default)
        {
            return ExtractVideoAsWebMCoreAsync(block, file, cancellationToken);
        }

        public Task StreamVideoAsWebMAsync(VfsBlock block, Stream destination, CancellationToken cancellationToken = default)
        {
            return StreamVideoAsWebMCoreAsync(block, file, destination, cancellationToken);
        }
    }
}
