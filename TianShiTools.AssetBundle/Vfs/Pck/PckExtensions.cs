using System.Buffers;
using System.Runtime.CompilerServices;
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
    private static EntryType ClassifyMagic(ReadOnlySpan<byte> magic)
    {
        if (magic.SequenceEqual("BKHD"u8)) return EntryType.Bank;
        if (magic.SequenceEqual("RIFF"u8) || magic.SequenceEqual("RIFX"u8)) return EntryType.Wem;
        if (magic.SequenceEqual("PLUG"u8)) return EntryType.Plug;
        return EntryType.Unknown;
    }

    extension(Stream stream)
    {
        public EntryType PeekPckEntryType()
        {
            Span<byte> magic = stackalloc byte[4];
            stream.ReadExactly(magic);
            stream.Seek(0, SeekOrigin.Begin);
            return ClassifyMagic(magic);
        }

        public async ValueTask<EntryType> PeekPckEntryTypeAsync(CancellationToken cancellationToken = default)
        {
            var rented = ArrayPool<byte>.Shared.Rent(4);
            try
            {
                await stream.ReadExactlyAsync(rented.AsMemory(0, 4), cancellationToken).ConfigureAwait(false);
                stream.Seek(0, SeekOrigin.Begin);
                return ClassifyMagic(rented.AsSpan(0, 4));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        public byte[] ReadFullPckEntry(int size)
        {
            var buffer = new byte[size];
            stream.ReadExactly(buffer);
            return buffer;
        }

        public async ValueTask<byte[]> ReadFullPckEntryAsync(int size, CancellationToken cancellationToken = default)
        {
            var buffer = new byte[size];
            await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer;
        }
    }

    private const int DefaultPckParseParallelism = 16;

    private static async Task<(string, PckContent)?> ParseSingleAudioPckAsync(
        VfsBlock block,
        string fileName,
        FVFBlockFileInfo fileInfo,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = block.OpenVfsExtractStream(in fileInfo);
            var content = await VfsPckReader.ReadPckContentAsync(
                    stream,
                    initialPrefetchBytes: VfsPckReader.DefaultInitialPrefetchBytes,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return (fileName, content);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    extension(VfsBlock block)
    {
        public Stream OpenPckFileStream(in FVFBlockFileInfo pckFile, PckFileEntry entry, bool decrypt)
        {
            return new VfsPckFileStream(block.OpenVfsExtractStream(in pckFile), entry, decrypt);
        }

        /// <summary>
        /// Asynchronously reads a single PCK entry into an in-memory <see cref="MemoryStream"/> in one read,
        /// avoiding multiple small/synchronous reads when decoding WEM/BNK entries over remote streams.
        /// </summary>
        public async ValueTask<MemoryStream> OpenBufferedPckFileStreamAsync(
            FVFBlockFileInfo pckFile,
            PckFileEntry entry,
            bool decrypt,
            CancellationToken cancellationToken = default)
        {
            if (!pckFile.bUseEncrypt
                && block.FileSource is { } fileSource
                && fileSource.TryOpenReadSlice(
                    block.BlockHash,
                    pckFile.FileSystemFileName,
                    pckFile.offset + entry.Offset,
                    entry.Size) is { } entrySlice)
            {
                await using (entrySlice.ConfigureAwait(false))
                {
                    var rawData = await entrySlice.ReadFullPckEntryAsync((int)entry.Size, cancellationToken)
                        .ConfigureAwait(false);
                    if (decrypt)
                        PckParser.DecipherInplace(rawData, (uint)entry.FileId, 0);
                    return new MemoryStream(rawData, writable: false);
                }
            }

            await using var pckStream = block.OpenPckFileStream(in pckFile, entry, decrypt);
            var data = await pckStream.ReadFullPckEntryAsync((int)entry.Size, cancellationToken)
                .ConfigureAwait(false);
            return new MemoryStream(data, writable: false);
        }

        public IAsyncEnumerable<(string, PckContent)> ParseAudioPckFromBlockAsync(
            CancellationToken cancellationToken = default)
        {
            return block.ParseAudioPckFromBlockAsync(DefaultPckParseParallelism, cancellationToken);
        }

        public async IAsyncEnumerable<(string, PckContent)> ParseAudioPckFromBlockAsync(
            int maxDegreeOfParallelism,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var pckFiles = new List<(string FileName, FVFBlockFileInfo FileInfo)>();
            foreach (var file in block.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!file.EndsWith(".pck", StringComparison.OrdinalIgnoreCase)) continue;
                if (!block.TryGetFile(file, out var fileInfo)) continue;
                pckFiles.Add((file, fileInfo));
            }

            if (pckFiles.Count == 0)
                yield break;

            var concurrency = Math.Max(1, maxDegreeOfParallelism);
            var inFlight = new List<Task<(string, PckContent)?>>(Math.Min(concurrency, pckFiles.Count));
            var nextIndex = 0;

            while (nextIndex < pckFiles.Count || inFlight.Count > 0)
            {
                while (nextIndex < pckFiles.Count && inFlight.Count < concurrency)
                {
                    var (fileName, fileInfo) = pckFiles[nextIndex++];
                    inFlight.Add(ParseSingleAudioPckAsync(block, fileName, fileInfo, cancellationToken));
                }

                var completed = await Task.WhenAny(inFlight).ConfigureAwait(false);
                inFlight.Remove(completed);

                var result = await completed.ConfigureAwait(false);
                if (result is { } parsed)
                    yield return parsed;
            }
        }
    }
}
