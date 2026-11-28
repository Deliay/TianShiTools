using System.Buffers;

namespace BydTools.Utils.Extensions;

public static class StreamExtensions
{
    public static void CopyBytes(this Stream inStream, Stream outStream, long? count = null)
    {
        if (count == null)
        {
            inStream.CopyTo(outStream);
            return;
        }

        long remaining = count.Value;
        if (remaining <= 0)
            return;

        byte[] buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(remaining, 64 * 1024));
        try
        {
            while (remaining > 0)
            {
                int toRead = (int)Math.Min(remaining, buffer.Length);
                int readNow = inStream.Read(buffer, 0, toRead);
                if (readNow == 0)
                    break;
                outStream.Write(buffer, 0, readNow);
                remaining -= readNow;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public static async ValueTask CopyBytesAsync(
        this Stream inStream,
        Stream outStream,
        long? count = null,
        CancellationToken cancellationToken = default
    )
    {
        if (count == null)
        {
            await inStream.CopyToAsync(outStream, cancellationToken).ConfigureAwait(false);
            return;
        }

        long remaining = count.Value;
        if (remaining <= 0)
            return;

        byte[] buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(remaining, 64 * 1024));
        try
        {
            while (remaining > 0)
            {
                int toRead = (int)Math.Min(remaining, buffer.Length);
                int readNow = await inStream
                    .ReadAsync(buffer.AsMemory(0, toRead), cancellationToken)
                    .ConfigureAwait(false);
                if (readNow == 0)
                    break;
                await outStream
                    .WriteAsync(buffer.AsMemory(0, readNow), cancellationToken)
                    .ConfigureAwait(false);
                remaining -= readNow;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
