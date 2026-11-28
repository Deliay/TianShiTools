using System.Buffers;
using System.Text;

namespace BydTools.VFS.SparkBuffer
{
    public static class BinaryReaderExtensions
    {
        public static SparkType ReadSparkType(this BinaryReader reader) =>
            (SparkType)reader.ReadByte();

        public static long Seek(
            this BinaryReader reader,
            long pos,
            SeekOrigin seekOrigin = SeekOrigin.Begin
        ) => reader.BaseStream.Seek(pos, seekOrigin);

        public static string ReadSparkBufferString(this BinaryReader reader)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(256);
            int length = 0;
            try
            {
                while (true)
                {
                    byte b = reader.ReadByte();
                    if (b == 0)
                        break;

                    if (length == buffer.Length)
                    {
                        byte[] next = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, next, 0, length);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = next;
                    }
                    buffer[length++] = b;
                }

                return length == 0 ? string.Empty : Encoding.UTF8.GetString(buffer, 0, length);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        public static string ReadSparkBufferStringOffset(this BinaryReader reader)
        {
            var stringOffset = reader.ReadInt32();
            if (stringOffset == -1)
                return string.Empty;

            var oldPosition = reader.BaseStream.Position;

            reader.Seek(stringOffset);
            var tmp = reader.ReadSparkBufferString();

            reader.BaseStream.Position = oldPosition;
            return tmp;
        }

        public static string ReadSparkBufferEnum(this BinaryReader reader, EnumType type)
        {
            var value = reader.ReadInt32();
            var enums = type.enums;
            for (int i = 0; i < enums.Length; i++)
            {
                if (enums[i].value == value)
                    return enums[i].name;
            }
            return value.ToString();
        }

        public static bool ReadSparkBufferBool(this BinaryReader reader)
        {
            var value = reader.ReadBoolean();
            reader.Align4Bytes();
            return value;
        }

        public static long ReadSparkBufferLong(this BinaryReader reader)
        {
            reader.Align8Bytes();
            return reader.ReadInt64();
        }

        public static double ReadSparkBufferDouble(this BinaryReader reader)
        {
            reader.Align8Bytes();
            return reader.ReadDouble();
        }

        public static void Align4Bytes(this BinaryReader reader)
        {
            long pos = reader.BaseStream.Position;
            long aligned = (pos - 1) + (4 - ((pos - 1) % 4));
            if (aligned != pos)
                reader.BaseStream.Position = aligned;
        }

        public static void Align8Bytes(this BinaryReader reader)
        {
            long pos = reader.BaseStream.Position;
            long aligned = (pos - 1) + (8 - ((pos - 1) % 8));
            if (aligned != pos)
                reader.BaseStream.Position = aligned;
        }
    }
}
