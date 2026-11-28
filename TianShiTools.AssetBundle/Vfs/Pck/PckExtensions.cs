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

    extension(VfsBlock block)
    {
        public Stream OpenPckFileStream(in FVFBlockFileInfo pckFile, PckFileEntry entry, bool decrypt)
        {
            return new VfsPckFileStream(block.OpenVfsExtractStream(in pckFile), entry, decrypt);
        }

        public async IAsyncEnumerable<(string, PckContent)> ParseAudioPckFromBlockAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var file in block.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!file.EndsWith(".pck", StringComparison.OrdinalIgnoreCase)) continue;
                if (!block.TryGetFile(file, out var fileInfo)) continue;

                PckContent? content;
                try
                {
                    await using var stream = block.OpenVfsExtractStream(in fileInfo);
                    await using var reader = await VfsPckReader.CreateAsync(stream, cancellationToken).ConfigureAwait(false);
                    content = await reader.ReadPckContentAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    continue;
                }

                yield return (file, content);
            }
        }
    }
}
