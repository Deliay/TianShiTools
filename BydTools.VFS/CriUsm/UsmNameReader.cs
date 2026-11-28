using System.Buffers.Binary;
using BydTools.Utils.Extensions;

namespace BydTools.VFS.CriUsm;

/// <summary>
/// Extracts embedded file names from CRI USM container headers.
/// </summary>
public static class UsmNameReader
{
    private const int CRID_SIGNATURE = 0x44495243; // "CRID" as little-endian int32
    private static ReadOnlySpan<byte> DIR_STREAM_TAG => "CRIUSF_DIR_STREAM"u8;

    /// <summary>
    /// Attempts to extract a .usm filename from the CRID header block.
    /// </summary>
    public static string? TryGetName(byte[] usmData) => TryGetName(usmData.AsSpan());

    /// <summary>
    /// Attempts to extract a .usm filename from the CRID header block.
    /// </summary>
    public static string? TryGetName(ReadOnlySpan<byte> usmData)
    {
        if (usmData.Length < 12)
            return null;

        int cridSign = BinaryPrimitives.ReadInt32LittleEndian(usmData);
        if (cridSign != CRID_SIGNATURE)
            return null;

        int blockSize = BinaryPrimitives.ReadInt32BigEndian(usmData[4..]);
        short payloadOffset = BinaryPrimitives.ReadInt16BigEndian(usmData[8..]);
        short paddingSize = BinaryPrimitives.ReadInt16BigEndian(usmData[10..]);

        int dataLen = blockSize - paddingSize - payloadOffset;
        if (dataLen <= 0 || 12 + dataLen > usmData.Length)
            return null;

        var buff = usmData.Slice(12, dataLen);

        int dirStreamIndex = buff.IndexOf(DIR_STREAM_TAG);
        if (dirStreamIndex < 0)
            return null;

        int offset = 18;
        while (dirStreamIndex + offset < buff.Length)
        {
            var str = buff[(dirStreamIndex + offset)..].ReadStringToNull();
            if (str.EndsWith(".usm", StringComparison.OrdinalIgnoreCase))
            {
                var root = Path.GetPathRoot(str);
                return string.IsNullOrEmpty(root) ? str : str[root.Length..];
            }
            offset += str.Length + 1;
        }

        return null;
    }
}
