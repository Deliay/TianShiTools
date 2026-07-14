using System.Buffers;

namespace BydTools.VFS.SparkBuffer;

public static class SparkBufferExtension
{
    extension(Stream stream)
    {
        public string DecryptSparkBuffer()
        {
            using var br = new BinaryReader(stream);
            return SparkBuffer.Decrypt(br);
        }
    }
}