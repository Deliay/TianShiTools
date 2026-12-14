using System.Text;
using System.Text.Json;

namespace BydTools.VFS.SparkBuffer;

public static class SparkBufferExtension
{
    extension(Stream stream)
    {
        public string DecryptSparkBuffer()
        {
            using var br = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            return SparkBuffer.Decrypt(br);
        }

        public ValueTask<string> DecryptSparkBufferAsync(CancellationToken cancellationToken = default) =>
            SparkBuffer.DecryptAsync(stream, cancellationToken);

        public ValueTask<byte[]> DecryptSparkBufferToUtf8Async(CancellationToken cancellationToken = default) =>
            SparkBuffer.DecryptToUtf8BytesAsync(stream, cancellationToken);

        public ValueTask<byte[]> DecryptSparkBufferToUtf8Async(JsonWriterOptions writerOptions, CancellationToken cancellationToken = default) =>
            SparkBuffer.DecryptToUtf8BytesAsync(stream, writerOptions, cancellationToken);

        public ValueTask DecryptSparkBufferToStreamAsync(Stream output, CancellationToken cancellationToken = default) =>
            SparkBuffer.DecryptToStreamAsync(stream, output, cancellationToken);
    }
}
