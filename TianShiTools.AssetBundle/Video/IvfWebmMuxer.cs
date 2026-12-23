using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using BydTools.VFS.CriUsm;

namespace TianShiTools.AssetBundle.Video;

/// <summary>
/// Pure-C# lossless remuxer that converts an IVF elementary video stream (VP9/VP8/AV1)
/// — or directly a CRI USM stream — into a standards-compliant, seekable WebM (Matroska/EBML)
/// container without any external native dependencies or video re-encoding.
/// </summary>
public static class IvfWebmMuxer
{
    private const uint DKIF_MAGIC_BE = 0x444B4946; // "DKIF"
    private const uint VP90_FOURCC_BE = 0x56503930; // "VP90"
    private const uint VP80_FOURCC_BE = 0x56503830; // "VP80"
    private const uint AV01_FOURCC_BE = 0x41563031; // "AV01"

    // EBML / Matroska Element IDs
    private const uint IdEbml = 0x1A45DFA3;
    private const uint IdEbmlVersion = 0x4286;
    private const uint IdEbmlReadVersion = 0x42F7;
    private const uint IdEbmlMaxIdLength = 0x42F2;
    private const uint IdEbmlMaxSizeLength = 0x42F3;
    private const uint IdDocType = 0x4282;
    private const uint IdDocTypeVersion = 0x4287;
    private const uint IdDocTypeReadVersion = 0x4285;

    private const uint IdSegment = 0x18538067;
    private const uint IdSeekHead = 0x114D9B74;
    private const uint IdSeek = 0x4DBB;
    private const uint IdSeekId = 0x53AB;
    private const uint IdSeekPosition = 0x53AC;
    private const uint IdVoid = 0xEC;

    private const uint IdInfo = 0x1549A966;
    private const uint IdTimestampScale = 0x2AD7B1;
    private const uint IdMuxingApp = 0x4D80;
    private const uint IdWritingApp = 0x5741;
    private const uint IdDuration = 0x4489;

    private const uint IdTracks = 0x1654AE6B;
    private const uint IdTrackEntry = 0xAE;
    private const uint IdTrackNumber = 0xD7;
    private const uint IdTrackUid = 0x73C5;
    private const uint IdTrackType = 0x83;
    private const uint IdFlagLacing = 0x9C;
    private const uint IdCodecId = 0x86;
    private const uint IdDefaultDuration = 0x23E383;
    private const uint IdVideo = 0xE0;
    private const uint IdPixelWidth = 0xB0;
    private const uint IdPixelHeight = 0xBA;

    private const uint IdCluster = 0x1F43B675;
    private const uint IdTimestamp = 0xE7;
    private const uint IdSimpleBlock = 0xA3;

    private const uint IdCues = 0x1C53BB6B;
    private const uint IdCuePoint = 0xBB;
    private const uint IdCueTime = 0xB3;
    private const uint IdCueTrackPositions = 0xB7;
    private const uint IdCueTrack = 0xF7;
    private const uint IdCueClusterPosition = 0xF1;

    private const ulong UnknownSize8 = 0x01FFFFFFFFFFFFFFUL;
    private const int SeekHeadReservationBytes = 96;
    private const long MaxClusterDurationMs = 30_000;
    private const long MinKeyframeClusterIntervalMs = 1_000;

    /// <summary>
    /// Streams a CRI USM container through <see cref="UsmVideoStream"/> and losslessly
    /// remuxes its embedded IVF video track into a WebM stream.
    /// </summary>
    public static async Task MuxFromUsmAsync(
        Stream usmStream,
        Stream webmOutput,
        CancellationToken cancellationToken = default)
    {
        await using var ivfStream = new UsmVideoStream(usmStream, leaveOpen: true);
        await MuxFromIvfAsync(ivfStream, webmOutput, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Losslessly remuxes an IVF elementary video stream into a WebM container.
    /// When <paramref name="webmOutput"/> is seekable, writes exact Segment/Cluster sizes,
    /// final Duration, SeekHead, and Cues for instant browser seeking.
    /// </summary>
    public static async Task MuxFromIvfAsync(
        Stream ivfStream,
        Stream webmOutput,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ivfStream);
        ArgumentNullException.ThrowIfNull(webmOutput);

        var ivfHeader = new byte[32];
        if (await ReadFullAsync(ivfStream, ivfHeader, cancellationToken).ConfigureAwait(false) < 32)
            throw new InvalidDataException("Stream ended before 32-byte IVF header could be read.");

        uint magic = BinaryPrimitives.ReadUInt32BigEndian(ivfHeader.AsSpan(0, 4));
        if (magic != DKIF_MAGIC_BE)
            throw new InvalidDataException($"Unsupported video stream magic 0x{magic:X8}; expected IVF (DKIF).");

        ushort headerLen = BinaryPrimitives.ReadUInt16LittleEndian(ivfHeader.AsSpan(6, 2));
        uint fourcc = BinaryPrimitives.ReadUInt32BigEndian(ivfHeader.AsSpan(8, 4));
        ushort width = BinaryPrimitives.ReadUInt16LittleEndian(ivfHeader.AsSpan(12, 2));
        ushort height = BinaryPrimitives.ReadUInt16LittleEndian(ivfHeader.AsSpan(14, 2));
        uint timebaseDen = BinaryPrimitives.ReadUInt32LittleEndian(ivfHeader.AsSpan(16, 4));
        uint timebaseNum = BinaryPrimitives.ReadUInt32LittleEndian(ivfHeader.AsSpan(20, 4));
        uint declaredFrameCount = BinaryPrimitives.ReadUInt32LittleEndian(ivfHeader.AsSpan(24, 4));

        if (timebaseDen == 0) timebaseDen = 30;
        if (timebaseNum == 0) timebaseNum = 1;

        string codecId = fourcc switch
        {
            VP90_FOURCC_BE => "V_VP9",
            VP80_FOURCC_BE => "V_VP8",
            AV01_FOURCC_BE => "V_AV1",
            _ => throw new NotSupportedException(
                $"Unsupported IVF video FourCC '{Encoding.ASCII.GetString(ivfHeader, 8, 4)}'.")
        };

        // Skip any extended IVF header bytes beyond 32
        if (headerLen > 32)
        {
            var extra = new byte[headerLen - 32];
            if (await ReadFullAsync(ivfStream, extra, cancellationToken).ConfigureAwait(false) < extra.Length)
                throw new InvalidDataException("Truncated extended IVF header.");
        }

        bool canSeek = webmOutput.CanSeek;

        // 1. Write EBML Header
        var ebmlHeader = BuildEbmlHeader();
        await webmOutput.WriteAsync(ebmlHeader, cancellationToken).ConfigureAwait(false);

        // 2. Write Segment header (8-byte VINT size placeholder)
        var segHeader = new byte[12];
        BinaryPrimitives.WriteUInt32BigEndian(segHeader.AsSpan(0, 4), IdSegment);
        BinaryPrimitives.WriteUInt64BigEndian(segHeader.AsSpan(4, 8), UnknownSize8);
        long segmentSizeOffset = canSeek ? webmOutput.Position + 4 : -1;
        await webmOutput.WriteAsync(segHeader, cancellationToken).ConfigureAwait(false);
        long segmentDataStart = canSeek ? webmOutput.Position : 0;

        // 3. Reserve fixed SeekHead slot (patched at end when seekable)
        long seekHeadOffset = canSeek ? webmOutput.Position : -1;
        if (canSeek)
        {
            var voidSlot = BuildVoidElement(SeekHeadReservationBytes);
            await webmOutput.WriteAsync(voidSlot, cancellationToken).ConfigureAwait(false);
        }

        // 4. Write Segment Info (with placeholder Duration)
        long infoOffset = canSeek ? webmOutput.Position : -1;
        double initialDurationMs = declaredFrameCount > 0
            ? (double)declaredFrameCount * 1000.0 * timebaseNum / timebaseDen
            : 0.0;
        var infoBytes = BuildInfoElement(initialDurationMs, out int durationValueRelOffset);
        long durationValueOffset = canSeek ? infoOffset + durationValueRelOffset : -1;
        await webmOutput.WriteAsync(infoBytes, cancellationToken).ConfigureAwait(false);

        // 5. Write Tracks
        long tracksOffset = canSeek ? webmOutput.Position : -1;
        ulong defaultDurationNs = (ulong)Math.Round(1_000_000_000.0 * timebaseNum / timebaseDen);
        var tracksBytes = BuildTracksElement(codecId, width, height, defaultDurationNs);
        await webmOutput.WriteAsync(tracksBytes, cancellationToken).ConfigureAwait(false);
        if (!canSeek)
        {
            await webmOutput.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        // 6. Stream IVF frames -> WebM Clusters + SimpleBlocks
        var frameHeader = new byte[12];
        byte[] frameBuf = ArrayPool<byte>.Shared.Rent(128 * 1024);
        var blockPrefix = new byte[16];
        var cues = new List<(long TimestampMs, long ClusterRelPos)>();

        bool hasOpenCluster = false;
        long clusterSizeOffset = -1;
        long clusterDataStart = 0;
        long clusterTimestampMs = 0;
        long lastPtsMs = 0;
        long prevPtsMs = 0;
        long frameCount = 0;

        try
        {
            while (true)
            {
                int hdrRead = await ReadFullAsync(ivfStream, frameHeader, cancellationToken).ConfigureAwait(false);
                if (hdrRead == 0)
                    break;
                if (hdrRead < 12)
                    break; // Tolerate trailing partial bytes at EOF

                uint frameSize = BinaryPrimitives.ReadUInt32LittleEndian(frameHeader.AsSpan(0, 4));
                ulong pts = BinaryPrimitives.ReadUInt64LittleEndian(frameHeader.AsSpan(4, 8));

                if (frameSize == 0)
                    continue;

                if (frameSize > frameBuf.Length)
                {
                    ArrayPool<byte>.Shared.Return(frameBuf);
                    frameBuf = ArrayPool<byte>.Shared.Rent((int)frameSize);
                }

                int payloadRead = await ReadFullAsync(ivfStream, frameBuf.AsMemory(0, (int)frameSize), cancellationToken)
                    .ConfigureAwait(false);
                if (payloadRead < (int)frameSize)
                    break;

                long ptsMs = ComputePtsMs(pts, timebaseNum, timebaseDen);
                bool isKeyframe = IsKeyframe(fourcc, frameBuf.AsSpan(0, (int)frameSize), frameCount);

                bool needNewCluster = !hasOpenCluster
                    || (ptsMs - clusterTimestampMs) > MaxClusterDurationMs
                    || (ptsMs < clusterTimestampMs)
                    || (isKeyframe && (ptsMs - clusterTimestampMs) >= MinKeyframeClusterIntervalMs);

                if (needNewCluster)
                {
                    if (hasOpenCluster && canSeek)
                    {
                        PatchSize8(webmOutput, clusterSizeOffset, webmOutput.Position - clusterDataStart);
                    }

                    long clusterStart = canSeek ? webmOutput.Position : 0;
                    if (canSeek && (isKeyframe || !hasOpenCluster))
                    {
                        cues.Add((ptsMs, clusterStart - segmentDataStart));
                    }

                    var clusterHeader = BuildClusterHeader(ptsMs, out int sizeOffsetRel);
                    clusterSizeOffset = canSeek ? clusterStart + sizeOffsetRel : -1;
                    await webmOutput.WriteAsync(clusterHeader, cancellationToken).ConfigureAwait(false);
                    clusterDataStart = canSeek ? clusterStart + 12 : 0; // 4B ID + 8B size
                    clusterTimestampMs = ptsMs;
                    hasOpenCluster = true;
                }

                short relTs = (short)Math.Clamp(ptsMs - clusterTimestampMs, short.MinValue, short.MaxValue);
                int prefixLen = WriteSimpleBlockHeader(blockPrefix, (int)frameSize, relTs, isKeyframe);
                await webmOutput.WriteAsync(blockPrefix.AsMemory(0, prefixLen), cancellationToken).ConfigureAwait(false);
                await webmOutput.WriteAsync(frameBuf.AsMemory(0, (int)frameSize), cancellationToken).ConfigureAwait(false);
                if (!canSeek && frameCount == 0)
                {
                    await webmOutput.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                prevPtsMs = lastPtsMs;
                lastPtsMs = ptsMs;
                frameCount++;
            }

            if (hasOpenCluster && canSeek)
            {
                PatchSize8(webmOutput, clusterSizeOffset, webmOutput.Position - clusterDataStart);
            }

            // 7. Write Cues & patch Segment Size / Duration / SeekHead
            if (canSeek)
            {
                long cuesOffset = webmOutput.Position;
                if (cues.Count > 0)
                {
                    var cuesBytes = BuildCuesElement(cues);
                    await webmOutput.WriteAsync(cuesBytes, cancellationToken).ConfigureAwait(false);
                }

                long segmentEnd = webmOutput.Position;
                PatchSize8(webmOutput, segmentSizeOffset, segmentEnd - segmentDataStart);

                // Patch Duration in Info
                double frameStepMs = frameCount >= 2 && lastPtsMs > prevPtsMs
                    ? (lastPtsMs - prevPtsMs)
                    : 1000.0 * timebaseNum / timebaseDen;
                double finalDurationMs = frameCount > 0 ? lastPtsMs + frameStepMs : 0.0;
                webmOutput.Position = durationValueOffset;
                var durBuf = new byte[8];
                BinaryPrimitives.WriteDoubleBigEndian(durBuf, finalDurationMs);
                await webmOutput.WriteAsync(durBuf, cancellationToken).ConfigureAwait(false);

                // Patch SeekHead
                var seekHead = BuildSeekHeadPadded(
                    SeekHeadReservationBytes,
                    infoOffset - segmentDataStart,
                    tracksOffset - segmentDataStart,
                    cues.Count > 0 ? cuesOffset - segmentDataStart : -1);
                webmOutput.Position = seekHeadOffset;
                await webmOutput.WriteAsync(seekHead, cancellationToken).ConfigureAwait(false);

                webmOutput.Position = segmentEnd;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(frameBuf);
        }
    }

    private static long ComputePtsMs(ulong pts, uint timebaseNum, uint timebaseDen)
    {
        UInt128 numerator = (UInt128)pts * 1000u * timebaseNum + (timebaseDen / 2u);
        return (long)(numerator / timebaseDen);
    }

    private static bool IsKeyframe(uint fourcc, ReadOnlySpan<byte> frame, long frameIndex)
    {
        if (frame.IsEmpty)
            return false;

        byte b0 = frame[0];
        if (fourcc == VP90_FOURCC_BE)
        {
            int frameMarker = (b0 >> 6) & 0x03;
            if (frameMarker != 2)
                return frameIndex == 0;

            int profile = (((b0 >> 4) & 1) << 1) | ((b0 >> 5) & 1);
            int showExisting = profile == 3 ? ((b0 >> 2) & 1) : ((b0 >> 3) & 1);
            int frameType = profile == 3 ? ((b0 >> 1) & 1) : ((b0 >> 2) & 1);
            return showExisting == 0 && frameType == 0;
        }

        if (fourcc == VP80_FOURCC_BE)
            return (b0 & 0x01) == 0;

        return frameIndex == 0;
    }

    private static int WriteSimpleBlockHeader(Span<byte> dst, int frameSize, short relTimestamp, bool isKeyframe)
    {
        int pos = 0;
        dst[pos++] = (byte)IdSimpleBlock; // 0xA3
        pos += WriteVintSize(dst[pos..], (ulong)(4 + frameSize));
        dst[pos++] = 0x81; // TrackNumber = 1 (VINT)
        BinaryPrimitives.WriteInt16BigEndian(dst.Slice(pos, 2), relTimestamp);
        pos += 2;
        dst[pos++] = isKeyframe ? (byte)0x80 : (byte)0x00;
        return pos;
    }

    private static byte[] BuildEbmlHeader()
    {
        using var body = new MemoryStream(64);
        WriteUIntElement(body, IdEbmlVersion, 1);
        WriteUIntElement(body, IdEbmlReadVersion, 1);
        WriteUIntElement(body, IdEbmlMaxIdLength, 4);
        WriteUIntElement(body, IdEbmlMaxSizeLength, 8);
        WriteStringElement(body, IdDocType, "webm");
        WriteUIntElement(body, IdDocTypeVersion, 4);
        WriteUIntElement(body, IdDocTypeReadVersion, 2);
        return WrapElement(IdEbml, body.ToArray());
    }

    private static byte[] BuildInfoElement(double durationMs, out int durationValueRelOffset)
    {
        using var body = new MemoryStream(96);
        WriteUIntElement(body, IdTimestampScale, 1_000_000);
        WriteStringElement(body, IdMuxingApp, "TianShiTools");
        WriteStringElement(body, IdWritingApp, "TianShiTools");

        // Duration (0x4489) as 8-byte IEEE 754 double
        WriteElementId(body, IdDuration);
        WriteVintSize(body, 8);
        int durOffsetInBody = (int)body.Position;
        Span<byte> durBuf = stackalloc byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(durBuf, durationMs);
        body.Write(durBuf);

        var bodyBytes = body.ToArray();
        var wrapped = WrapElement(IdInfo, bodyBytes, out int headerLen);
        durationValueRelOffset = headerLen + durOffsetInBody;
        return wrapped;
    }

    private static byte[] BuildTracksElement(string codecId, ushort width, ushort height, ulong defaultDurationNs)
    {
        using var videoBody = new MemoryStream(16);
        WriteUIntElement(videoBody, IdPixelWidth, width);
        WriteUIntElement(videoBody, IdPixelHeight, height);

        using var trackBody = new MemoryStream(64);
        WriteUIntElement(trackBody, IdTrackNumber, 1);
        WriteUIntElement(trackBody, IdTrackUid, 1);
        WriteUIntElement(trackBody, IdTrackType, 1); // Video
        WriteUIntElement(trackBody, IdFlagLacing, 0);
        WriteStringElement(trackBody, IdCodecId, codecId);
        if (defaultDurationNs > 0)
            WriteUIntElement(trackBody, IdDefaultDuration, defaultDurationNs);
        var videoEl = WrapElement(IdVideo, videoBody.ToArray());
        trackBody.Write(videoEl);

        var trackEntry = WrapElement(IdTrackEntry, trackBody.ToArray());
        return WrapElement(IdTracks, trackEntry);
    }

    private static byte[] BuildClusterHeader(long timestampMs, out int sizeOffsetRel)
    {
        using var ms = new MemoryStream(24);
        WriteElementId(ms, IdCluster);
        sizeOffsetRel = (int)ms.Position;
        Span<byte> sizeBuf = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(sizeBuf, UnknownSize8);
        ms.Write(sizeBuf);
        WriteUIntElement(ms, IdTimestamp, (ulong)Math.Max(0, timestampMs));
        return ms.ToArray();
    }

    private static byte[] BuildCuesElement(List<(long TimestampMs, long ClusterRelPos)> cues)
    {
        using var body = new MemoryStream(cues.Count * 24);
        foreach (var (tsMs, relPos) in cues)
        {
            using var trackPos = new MemoryStream(16);
            WriteUIntElement(trackPos, IdCueTrack, 1);
            WriteUIntElement(trackPos, IdCueClusterPosition, (ulong)relPos);

            using var cuePoint = new MemoryStream(24);
            WriteUIntElement(cuePoint, IdCueTime, (ulong)Math.Max(0, tsMs));
            cuePoint.Write(WrapElement(IdCueTrackPositions, trackPos.ToArray()));

            body.Write(WrapElement(IdCuePoint, cuePoint.ToArray()));
        }
        return WrapElement(IdCues, body.ToArray());
    }

    private static byte[] BuildSeekHeadPadded(int totalReservedBytes, long infoRelPos, long tracksRelPos, long cuesRelPos)
    {
        using var body = new MemoryStream(64);
        WriteSeekEntry(body, IdInfo, infoRelPos);
        WriteSeekEntry(body, IdTracks, tracksRelPos);
        if (cuesRelPos >= 0)
            WriteSeekEntry(body, IdCues, cuesRelPos);

        var seekHead = WrapElement(IdSeekHead, body.ToArray());
        int remaining = totalReservedBytes - seekHead.Length;
        if (remaining < 2)
            return BuildVoidElement(totalReservedBytes);

        var result = new byte[totalReservedBytes];
        Buffer.BlockCopy(seekHead, 0, result, 0, seekHead.Length);
        var voidPad = BuildVoidElement(remaining);
        Buffer.BlockCopy(voidPad, 0, result, seekHead.Length, voidPad.Length);
        return result;
    }

    private static void WriteSeekEntry(Stream s, uint targetElementId, long relPos)
    {
        using var entry = new MemoryStream(20);
        Span<byte> idBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(idBytes, targetElementId);
        WriteBinaryElement(entry, IdSeekId, idBytes);
        WriteUIntElement(entry, IdSeekPosition, (ulong)relPos);
        s.Write(WrapElement(IdSeek, entry.ToArray()));
    }

    private static byte[] BuildVoidElement(int totalLength)
    {
        if (totalLength < 2)
            throw new ArgumentOutOfRangeException(nameof(totalLength));

        var result = new byte[totalLength];
        result[0] = (byte)IdVoid; // 0xEC
        if (totalLength - 2 <= 126)
        {
            result[1] = (byte)(0x80 | (totalLength - 2));
        }
        else
        {
            int payloadLen = totalLength - 3;
            result[1] = (byte)(0x40 | ((payloadLen >> 8) & 0x3F));
            result[2] = (byte)(payloadLen & 0xFF);
        }
        return result;
    }

    private static void PatchSize8(Stream s, long sizeOffset, long payloadSize)
    {
        long savedPos = s.Position;
        s.Position = sizeOffset;
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(buf, 0x0100000000000000UL | (ulong)payloadSize);
        s.Write(buf);
        s.Position = savedPos;
    }

    private static byte[] WrapElement(uint id, ReadOnlySpan<byte> body) =>
        WrapElement(id, body, out _);

    private static byte[] WrapElement(uint id, ReadOnlySpan<byte> body, out int headerLen)
    {
        Span<byte> hdr = stackalloc byte[12];
        int pos = WriteElementId(hdr, id);
        pos += WriteVintSize(hdr[pos..], (ulong)body.Length);
        headerLen = pos;

        var result = new byte[pos + body.Length];
        hdr[..pos].CopyTo(result);
        body.CopyTo(result.AsSpan(pos));
        return result;
    }

    private static void WriteUIntElement(Stream s, uint id, ulong value)
    {
        Span<byte> valBuf = stackalloc byte[8];
        int len = EncodeMinimalUInt(valBuf, value);
        WriteElementId(s, id);
        WriteVintSize(s, (ulong)len);
        s.Write(valBuf[..len]);
    }

    private static void WriteStringElement(Stream s, uint id, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteElementId(s, id);
        WriteVintSize(s, (ulong)bytes.Length);
        s.Write(bytes);
    }

    private static void WriteBinaryElement(Stream s, uint id, ReadOnlySpan<byte> value)
    {
        WriteElementId(s, id);
        WriteVintSize(s, (ulong)value.Length);
        s.Write(value);
    }

    private static int EncodeMinimalUInt(Span<byte> dst, ulong value)
    {
        if (value == 0)
        {
            dst[0] = 0;
            return 1;
        }

        int len = 0;
        for (int shift = 56; shift >= 0; shift -= 8)
        {
            byte b = (byte)(value >> shift);
            if (len > 0 || b != 0)
                dst[len++] = b;
        }
        return len;
    }

    private static void WriteElementId(Stream s, uint id)
    {
        Span<byte> buf = stackalloc byte[4];
        int len = WriteElementId(buf, id);
        s.Write(buf[..len]);
    }

    private static int WriteElementId(Span<byte> dst, uint id)
    {
        if (id <= 0xFF)
        {
            dst[0] = (byte)id;
            return 1;
        }
        if (id <= 0xFFFF)
        {
            BinaryPrimitives.WriteUInt16BigEndian(dst, (ushort)id);
            return 2;
        }
        if (id <= 0xFFFFFF)
        {
            dst[0] = (byte)(id >> 16);
            dst[1] = (byte)(id >> 8);
            dst[2] = (byte)id;
            return 3;
        }
        BinaryPrimitives.WriteUInt32BigEndian(dst, id);
        return 4;
    }

    private static void WriteVintSize(Stream s, ulong size)
    {
        Span<byte> buf = stackalloc byte[8];
        int len = WriteVintSize(buf, size);
        s.Write(buf[..len]);
    }

    private static int WriteVintSize(Span<byte> dst, ulong size)
    {
        if (size < 0x7F)
        {
            dst[0] = (byte)(0x80 | size);
            return 1;
        }
        if (size < 0x3FFF)
        {
            BinaryPrimitives.WriteUInt16BigEndian(dst, (ushort)(0x4000 | size));
            return 2;
        }
        if (size < 0x1FFFFF)
        {
            uint v = (uint)(0x200000 | size);
            dst[0] = (byte)(v >> 16);
            dst[1] = (byte)(v >> 8);
            dst[2] = (byte)v;
            return 3;
        }
        if (size < 0x0FFFFFFF)
        {
            BinaryPrimitives.WriteUInt32BigEndian(dst, (uint)(0x10000000 | size));
            return 4;
        }
        BinaryPrimitives.WriteUInt64BigEndian(dst, 0x0100000000000000UL | size);
        return 8;
    }

    private static async ValueTask<int> ReadFullAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer[total..], cancellationToken).ConfigureAwait(false);
            if (n == 0)
                break;
            total += n;
        }
        return total;
    }
}
