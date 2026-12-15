using System.Buffers;
using System.Buffers.Binary;

namespace BydTools.VFS.CriUsm;

/// <summary>
/// Demultiplexes CRI USM (Sofdec2) containers into separate video and audio streams.
/// Ported from VGMToolbox (CriUsmStream / MpegStream) with in-memory processing.
/// </summary>
public static class CriUsmDemuxer
{
    private static ReadOnlySpan<byte> CRID_SIG => "CRID"u8;
    private static ReadOnlySpan<byte> SFV_SIG => "@SFV"u8;
    private static ReadOnlySpan<byte> SFA_SIG => "@SFA"u8;
    private static ReadOnlySpan<byte> SBT_SIG => "@SBT"u8;
    private static ReadOnlySpan<byte> CUE_SIG => "@CUE"u8;
    private static ReadOnlySpan<byte> ALP_SIG => "@ALP"u8;

    private static ReadOnlySpan<byte> HEADER_END_MARKER =>
        "#HEADER END     ===============\0"u8;

    private static ReadOnlySpan<byte> METADATA_END_MARKER =>
        "#METADATA END   ===============\0"u8;

    private static ReadOnlySpan<byte> CONTENTS_END_MARKER =>
        "#CONTENTS END   ===============\0"u8;

    private static ReadOnlySpan<byte> AIXF_SIG => "AIXF"u8;
    private static ReadOnlySpan<byte> HCA_SIG => "HCA\0"u8;
    private static ReadOnlySpan<byte> IVF_SIG => "DKIF"u8;

    private const int SEARCH_BUFFER_SIZE = 71680;

    /// <summary>
    /// Demultiplexes USM data into separate video (.m2v) and audio (.adx/.hca/.aix) files.
    /// </summary>
    public static string[] Demux(byte[] usmData, string outputBasePath)
    {
        using var stream = new MemoryStream(usmData, writable: false);
        return Demux(stream, outputBasePath);
    }

    /// <summary>
    /// Asynchronously demultiplexes USM data into separate video and audio files.
    /// </summary>
    public static async ValueTask<string[]> DemuxAsync(
        byte[] usmData,
        string outputBasePath,
        CancellationToken cancellationToken = default
    )
    {
        using var stream = new MemoryStream(usmData, writable: false);
        return await DemuxAsync(stream, outputBasePath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Demultiplexes a USM stream into separate video (.m2v) and audio (.adx/.hca/.aix) files.
    /// </summary>
    public static string[] Demux(Stream stream, string outputBasePath)
    {
        var streamWriters = CollectStreams(stream);
        if (streamWriters is null)
            return [];

        try
        {
            return FinalizeStreams(streamWriters, outputBasePath);
        }
        finally
        {
            foreach (var ms in streamWriters.Values)
                ms.Dispose();
        }
    }

    /// <summary>
    /// Asynchronously demultiplexes a USM stream into separate video (.m2v) and audio (.adx/.hca/.aix) files.
    /// </summary>
    public static async ValueTask<string[]> DemuxAsync(
        Stream stream,
        string outputBasePath,
        CancellationToken cancellationToken = default
    )
    {
        var streamWriters = CollectStreams(stream);
        if (streamWriters is null)
            return [];

        try
        {
            return await FinalizeStreamsAsync(streamWriters, outputBasePath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            foreach (var ms in streamWriters.Values)
                ms.Dispose();
        }
    }

    private static Dictionary<uint, MemoryStream>? CollectStreams(Stream stream)
    {
        long fileSize = stream.Length;
        long currentOffset = FindPattern(stream, 0, CRID_SIG);
        if (currentOffset < 0)
            return null;

        var streamWriters = new Dictionary<uint, MemoryStream>();
        Span<byte> headerBuf = stackalloc byte[13];
        byte[] payloadBuf = ArrayPool<byte>.Shared.Rent(64 * 1024);

        try
        {
            while (currentOffset < fileSize)
            {
                stream.Position = currentOffset;
                int headerRead = stream.Read(headerBuf[..8]);
                if (headerRead < 8)
                    break;

                ReadOnlySpan<byte> blockId = headerBuf[..4];
                if (!IsKnownPacket(blockId))
                    break;

                uint blockIdVal = BitConverter.ToUInt32(blockId);
                uint blockSize = BinaryPrimitives.ReadUInt32BigEndian(headerBuf.Slice(4, 4));

                bool isAudio = blockId.SequenceEqual(SFA_SIG);
                bool isVideo = blockId.SequenceEqual(SFV_SIG);

                if (isAudio || isVideo)
                {
                    int extraToRead = isAudio ? 5 : 4;
                    stream.ReadExactly(headerBuf.Slice(8, extraToRead));

                    byte streamId = isAudio ? headerBuf[0xC] : (byte)0;
                    uint streamKey = (uint)(streamId | blockIdVal);

                    if (!streamWriters.TryGetValue(streamKey, out var ms))
                    {
                        ms = new MemoryStream();
                        streamWriters[streamKey] = ms;
                    }

                    int headerSkip = BinaryPrimitives.ReadUInt16BigEndian(headerBuf.Slice(8, 2));
                    int footerSkip = BinaryPrimitives.ReadUInt16BigEndian(headerBuf.Slice(10, 2));
                    int cutSize = (int)(blockSize - headerSkip - footerSkip);

                    if (cutSize > 0)
                    {
                        if (cutSize > payloadBuf.Length)
                        {
                            ArrayPool<byte>.Shared.Return(payloadBuf);
                            payloadBuf = ArrayPool<byte>.Shared.Rent(cutSize);
                        }

                        long dataStart = currentOffset + 8 + headerSkip;
                        stream.Position = dataStart;
                        stream.ReadExactly(payloadBuf, 0, cutSize);
                        ms.Write(payloadBuf, 0, cutSize);
                    }
                }

                currentOffset += 8 + blockSize;
            }

            return streamWriters;
        }
        catch
        {
            foreach (var ms in streamWriters.Values)
                ms.Dispose();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(payloadBuf);
        }
    }

    private static bool TryLocateStreamPayload(
        MemoryStream ms,
        out ReadOnlyMemory<byte> payload,
        out int dataStart
    )
    {
        ReadOnlySpan<byte> buf = ms.GetBuffer().AsSpan(0, (int)ms.Length);

        int headerEndOff = buf.IndexOf(HEADER_END_MARKER);
        int metadataEndOff = buf.IndexOf(METADATA_END_MARKER);

        if (headerEndOff >= 0 || metadataEndOff >= 0)
        {
            int furthest = Math.Max(headerEndOff, metadataEndOff);
            dataStart = furthest + METADATA_END_MARKER.Length;
        }
        else
        {
            dataStart = 0;
        }

        if (dataStart >= buf.Length)
        {
            payload = default;
            return false;
        }

        int relContentEnd = buf[dataStart..].IndexOf(CONTENTS_END_MARKER);
        int dataLength = relContentEnd > 0 ? relContentEnd : buf.Length - dataStart;

        if (dataLength <= 0)
        {
            payload = default;
            return false;
        }

        payload = ms.GetBuffer().AsMemory(dataStart, dataLength);
        return true;
    }

    private static string[] FinalizeStreams(
        Dictionary<uint, MemoryStream> streams,
        string outputBasePath
    )
    {
        var outputFiles = new List<string>(streams.Count);
        var outputDir = Path.GetDirectoryName(outputBasePath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            Directory.CreateDirectory(outputDir);

        foreach (var (streamKey, ms) in streams)
        {
            if (!TryLocateStreamPayload(ms, out var payload, out _))
                continue;

            bool isAudio = IsAudioStreamKey(streamKey);
            string ext = isAudio
                ? DetectAudioExtension(payload.Span)
                : DetectVideoExtension(payload.Span);
            string outputPath = GetUniqueOutputPath(outputBasePath, ext);

            using var fs = File.Create(outputPath);
            fs.Write(payload.Span);

            outputFiles.Add(outputPath);
        }

        return outputFiles.ToArray();
    }

    private static async ValueTask<string[]> FinalizeStreamsAsync(
        Dictionary<uint, MemoryStream> streams,
        string outputBasePath,
        CancellationToken cancellationToken
    )
    {
        var outputFiles = new List<string>(streams.Count);
        var outputDir = Path.GetDirectoryName(outputBasePath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            Directory.CreateDirectory(outputDir);

        foreach (var (streamKey, ms) in streams)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryLocateStreamPayload(ms, out var payload, out _))
                continue;

            bool isAudio = IsAudioStreamKey(streamKey);
            string ext = isAudio
                ? DetectAudioExtension(payload.Span)
                : DetectVideoExtension(payload.Span);
            string outputPath = GetUniqueOutputPath(outputBasePath, ext);

            await using var fs = new FileStream(
                outputPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                FileOptions.Asynchronous
            );
            await fs.WriteAsync(payload, cancellationToken).ConfigureAwait(false);

            outputFiles.Add(outputPath);
        }

        return outputFiles.ToArray();
    }

    private static bool IsKnownPacket(ReadOnlySpan<byte> sig) =>
        sig.SequenceEqual(CRID_SIG)
        || sig.SequenceEqual(SFV_SIG)
        || sig.SequenceEqual(SFA_SIG)
        || sig.SequenceEqual(SBT_SIG)
        || sig.SequenceEqual(CUE_SIG)
        || sig.SequenceEqual(ALP_SIG);

    private static bool IsAudioStreamKey(uint streamKey)
    {
        Span<byte> blockBytes = stackalloc byte[4];
        BitConverter.TryWriteBytes(blockBytes, streamKey & 0xFFFFFFF0);
        return blockBytes.SequenceEqual(SFA_SIG);
    }

    private static string DetectVideoExtension(ReadOnlySpan<byte> signature)
    {
        if (signature.Length >= 4 && signature[..4].SequenceEqual(IVF_SIG))
            return ".ivf";
        return ".m2v";
    }

    private static string DetectAudioExtension(ReadOnlySpan<byte> signature)
    {
        if (signature.Length >= 4 && signature[..4].SequenceEqual(AIXF_SIG))
            return ".aix";
        if (signature.Length >= 1 && signature[0] == 0x80)
            return ".adx";
        if (signature.Length >= 4 && signature[..4].SequenceEqual(HCA_SIG))
            return ".hca";
        return ".bin";
    }

    private static string GetUniqueOutputPath(string basePath, string ext)
    {
        string path = basePath + ext;
        if (!File.Exists(path))
            return path;

        string dir = Path.GetDirectoryName(basePath) ?? ".";
        string name = Path.GetFileNameWithoutExtension(basePath);
        int n = 1;
        do
        {
            path = Path.Combine(dir, $"{name}_{n}{ext}");
            n++;
        } while (File.Exists(path));

        return path;
    }

    internal static long FindPattern(Stream stream, long startOffset, ReadOnlySpan<byte> pattern)
    {
        if (stream is MemoryStream ms && ms.TryGetBuffer(out var seg))
        {
            if (startOffset >= seg.Count)
                return -1;
            int idx = seg.AsSpan((int)startOffset).IndexOf(pattern);
            return idx >= 0 ? startOffset + idx : -1;
        }

        byte[] buffer = ArrayPool<byte>.Shared.Rent(SEARCH_BUFFER_SIZE);
        try
        {
            long absoluteOffset = startOffset;

            while (absoluteOffset < stream.Length)
            {
                stream.Position = absoluteOffset;
                int bytesRead = stream.Read(buffer, 0, SEARCH_BUFFER_SIZE);
                if (bytesRead < pattern.Length)
                    break;

                int idx = buffer.AsSpan(0, bytesRead).IndexOf(pattern);
                if (idx >= 0)
                    return absoluteOffset + idx;

                absoluteOffset += bytesRead - pattern.Length + 1;
            }

            return -1;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
