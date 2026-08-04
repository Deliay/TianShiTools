using System.IO;
using System.Text;
using WwiseParserLib.Structures.Chunks;

namespace WwiseParserLib.Parsers
{
    /// <summary>
    /// Parser for BKHD (header) chunks.
    /// </summary>
    public static class BKHDParser
    {
        /// <summary>
        /// Parses a BKHD chunk.
        /// </summary>
        /// <param name="blob">Chunk data to parse, without the leading type magic.</param>
        /// <returns>The parsed chunk.</returns>
        public static SoundBankHeaderChunk Parse(byte[] blob)
        {
            using var stream = new MemoryStream(blob);
            return Parse(stream);
        }

        /// <summary>
        /// Parses a BKHD chunk.
        /// </summary>
        /// <param name="stream">Chunk data to parse, without the leading type magic.</param>
        /// <returns>The parsed chunk.</returns>
        public static SoundBankHeaderChunk Parse(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, true);
            var bkhdSection = new SoundBankHeaderChunk((int)stream.Length)
            {
                SoundBankVersion = reader.ReadUInt32(), // 0x86 wwise 2019
                SoundBankId = reader.ReadUInt32()
            };

            return bkhdSection;
        }
    }
}
