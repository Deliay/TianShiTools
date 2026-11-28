using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;

namespace BydTools.VFS;

/// <summary>
/// Represents the main information structure of a VFS block (BLC file).
/// Each VFBlockMainInfo corresponds to a single BLC file.
/// </summary>
public class VFBlockMainInfo
{
    /// <summary>
    /// Parses VFBlockMainInfo from decrypted BLC file bytes.
    /// </summary>
    /// <param name="bytes">The decrypted byte array containing the BLC data.</param>
    /// <param name="offset">The starting offset (typically BLOCK_HEAD_LEN after decryption).</param>
    public VFBlockMainInfo(byte[] bytes, int offset = 0)
        : this(bytes.AsSpan(offset))
    {
    }

    /// <summary>
    /// Parses VFBlockMainInfo from decrypted BLC file span.
    /// </summary>
    public VFBlockMainInfo(ReadOnlySpan<byte> bytes)
    {
        const int UInt128Size = 16;
        int offset = 0;

        // Read version (4 bytes, little-endian)
        version = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
        offset += sizeof(int);

        // Clamp illegal version values (mirrors game logic: version > 10 → forced to 3)
        if (version > 10)
            version = 3;

        // Skip 16 bytes: remaining nonce (8B) + decrypted header (version 4B + unknown 4B).
        // Release version added 4 bytes to the header compared to CBT3.
        offset += 16;

        // Read groupCfgName (2 bytes length + UTF-8 string)
        ushort groupCfgNameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
        offset += sizeof(ushort);
        groupCfgName = Encoding.UTF8.GetString(bytes.Slice(offset, groupCfgNameLength));
        offset += groupCfgNameLength;

        // groupCfgHashName is 8 bytes long but only the first 4 bytes are valid.
        groupCfgHashName = BinaryPrimitives
            .ReadUInt32BigEndian(bytes[offset..])
            .ToString("X8");
        offset += sizeof(long); // Skip full 8 bytes as per the structure

        // Read groupFileInfoNum (4 bytes, little-endian)
        groupFileInfoNum = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
        offset += sizeof(int);

        // Read groupChunksLength (8 bytes, little-endian)
        groupChunksLength = BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]);
        offset += sizeof(long);

        // Read blockType (1 byte)
        blockType = (EVFSBlockType)bytes[offset++];

        // Read chunk count and allocate array
        var chunkCount = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
        allChunks = new FVFBlockChunkInfo[chunkCount];
        offset += sizeof(int);

        // Parse each chunk
        foreach (ref var chunk in allChunks.AsSpan())
        {
            // Read md5Name (16 bytes as UInt128, little-endian)
            chunk.md5Name = BinaryPrimitives.ReadUInt128LittleEndian(bytes[offset..]);
            offset += UInt128Size;

            // Read contentMD5 (16 bytes as UInt128, little-endian)
            chunk.contentMD5 = BinaryPrimitives.ReadUInt128LittleEndian(bytes[offset..]);
            offset += UInt128Size;

            // Read length (8 bytes, little-endian)
            chunk.length = BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]);
            offset += sizeof(long);

            // Read blockType (1 byte)
            chunk.blockType = (EVFSBlockType)bytes[offset++];

            // EVFSFileTag (serialized as int32, only low byte is meaningful)
            chunk.fileTag = (EVFSFileTag)
                (byte)BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
            if (chunk.blockType == EVFSBlockType.AuditAudio) offset += sizeof(int);
            else offset += sizeof(long);

            // Read file count and allocate array
            var fileCount = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
            chunk.files = new FVFBlockFileInfo[fileCount];
            offset += sizeof(int);

            // Parse each file in the chunk
            foreach (ref var file in chunk.files.AsSpan())
            {
                // Read fileName (2 bytes length + UTF-8 string)
                ushort fileNameLength = BinaryPrimitives.ReadUInt16LittleEndian(
                    bytes[offset..]
                );
                offset += sizeof(ushort);
                file.fileName = Encoding.UTF8.GetString(bytes.Slice(offset, fileNameLength));
                offset += fileNameLength;

                // Read fileNameHash (8 bytes, little-endian)
                file.fileNameHash = BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]);
                offset += sizeof(long);

                // Read fileChunkMD5Name (16 bytes as UInt128, little-endian)
                file.fileChunkMD5Name = BinaryPrimitives.ReadUInt128LittleEndian(
                    bytes[offset..]
                );
                offset += UInt128Size;

                // Read fileDataMD5 (16 bytes as UInt128, little-endian)
                file.fileDataMD5 = BinaryPrimitives.ReadUInt128LittleEndian(bytes[offset..]);
                offset += UInt128Size;

                // Read offset (8 bytes, little-endian)
                file.offset = BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]);
                offset += sizeof(long);

                // Read len (8 bytes, little-endian)
                file.len = BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]);
                offset += sizeof(long);

                // Read blockType (1 byte)
                file.blockType = (EVFSBlockType)bytes[offset++];

                // Read bUseEncrypt (1 byte, non-zero is true)
                file.bUseEncrypt = bytes[offset++] != 0;

                // If encrypted, read ivSeed (8 bytes, little-endian)
                if (file.bUseEncrypt)
                {
                    file.ivSeed = BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]);
                    offset += sizeof(long);
                }

                // EVFSFileTag (serialized as int32, only low byte is meaningful)
                file.fileTag = (EVFSFileTag)
                    (byte)BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
                if (file.blockType == EVFSBlockType.AuditAudio) offset += sizeof(int);
                else offset += sizeof(long);
            }
        }
    }

    /// <summary>
    /// VFS protocol version (typically 3).
    /// </summary>
    [JsonInclude]
    public int version;

    /// <summary>
    /// The configuration name of this block group (e.g., "BundleManifest", "Audio").
    /// This matches the groupCfgName in the BLC file.
    /// </summary>
    [JsonInclude]
    public string groupCfgName;

    /// <summary>
    /// The hash name of this block group as a hex string (e.g., "1CDDBF1F").
    /// This is used as the directory name in the VFS folder.
    /// </summary>
    [JsonInclude]
    public string groupCfgHashName;

    /// <summary>
    /// The total number of virtual files in this block group.
    /// </summary>
    [JsonInclude]
    public int groupFileInfoNum;

    /// <summary>
    /// The total length of all chunks in this block group in bytes.
    /// </summary>
    [JsonInclude]
    public long groupChunksLength;

    /// <summary>
    /// The block type of this group.
    /// </summary>
    [JsonInclude]
    public EVFSBlockType blockType;

    /// <summary>
    /// Array of chunk information. Each chunk corresponds to a CHK file.
    /// </summary>
    public FVFBlockChunkInfo[] allChunks;
}
