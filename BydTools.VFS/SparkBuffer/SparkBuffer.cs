using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.ObjectPool;

namespace BydTools.VFS.SparkBuffer
{
    /// <summary>
    /// Provides functionality to dump SparkBuffer binary files to JSON format.
    /// </summary>
    public class SparkBuffer
    {
        private static readonly DefaultObjectPoolProvider SparkBufferPoolProvider = new();
        private static readonly ObjectPool<SparkBuffer> Pool = SparkBufferPoolProvider.Create(new SparkBufferPoolPolicy());

        private static readonly JsonWriterOptions WriterOptions = new()
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        internal readonly SparkManager manager = new();

        public static string Decrypt(BinaryReader data)
        {
            var instance = Pool.Get();
            try
            {
                return instance.DecryptCore(data);
            }
            finally
            {
                Pool.Return(instance);
            }
        }

        /// <summary>
        /// Decrypts SparkBuffer data from bytes and returns JSON string representation.
        /// </summary>
        public static string Decrypt(byte[] data) => Decrypt(data.AsSpan());

        /// <summary>
        /// Decrypts SparkBuffer data from a read-only byte span and returns JSON string representation.
        /// </summary>
        public static string Decrypt(ReadOnlySpan<byte> data)
        {
            var instance = Pool.Get();
            try
            {
                var buffer = new ArrayBufferWriter<byte>(Math.Max(1024, data.Length * 2));
                using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
                {
                    instance.DecryptToWriter(data, writer);
                    writer.Flush();
                }
                return Encoding.UTF8.GetString(buffer.WrittenSpan);
            }
            finally
            {
                Pool.Return(instance);
            }
        }

        /// <summary>
        /// Decrypts SparkBuffer data from a read-only byte span directly to UTF-8 JSON bytes.
        /// </summary>
        public static byte[] DecryptToUtf8Bytes(ReadOnlySpan<byte> data) =>
            DecryptToUtf8Bytes(data, WriterOptions);

        /// <summary>
        /// Decrypts SparkBuffer data from a read-only byte span directly to UTF-8 JSON bytes using custom writer options.
        /// </summary>
        public static byte[] DecryptToUtf8Bytes(ReadOnlySpan<byte> data, JsonWriterOptions writerOptions)
        {
            var instance = Pool.Get();
            try
            {
                var buffer = new ArrayBufferWriter<byte>(Math.Max(1024, data.Length * 2));
                using (var writer = new Utf8JsonWriter(buffer, writerOptions))
                {
                    instance.DecryptToWriter(data, writer);
                    writer.Flush();
                }
                return buffer.WrittenSpan.ToArray();
            }
            finally
            {
                Pool.Return(instance);
            }
        }

        /// <summary>
        /// Decrypts SparkBuffer data from a read-only byte span and streams UTF-8 JSON directly into <paramref name="output"/>.
        /// </summary>
        public static void DecryptToStream(ReadOnlySpan<byte> data, Stream output)
        {
            var instance = Pool.Get();
            try
            {
                using var writer = new Utf8JsonWriter(output, WriterOptions);
                instance.DecryptToWriter(data, writer);
                writer.Flush();
            }
            finally
            {
                Pool.Return(instance);
            }
        }

        /// <summary>
        /// Asynchronously reads SparkBuffer data from <paramref name="input"/> and returns JSON string.
        /// </summary>
        public static async ValueTask<string> DecryptAsync(
            Stream input,
            CancellationToken cancellationToken = default
        )
        {
            var (rented, length) = await ReadStreamToBufferAsync(input, cancellationToken).ConfigureAwait(false);
            try
            {
                return Decrypt(rented.AsSpan(0, length));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        /// <summary>
        /// Asynchronously reads SparkBuffer data from <paramref name="input"/> and returns UTF-8 JSON bytes.
        /// </summary>
        public static ValueTask<byte[]> DecryptToUtf8BytesAsync(
            Stream input,
            CancellationToken cancellationToken = default
        ) => DecryptToUtf8BytesAsync(input, WriterOptions, cancellationToken);

        /// <summary>
        /// Asynchronously reads SparkBuffer data from <paramref name="input"/> and returns UTF-8 JSON bytes using custom writer options.
        /// </summary>
        public static async ValueTask<byte[]> DecryptToUtf8BytesAsync(
            Stream input,
            JsonWriterOptions writerOptions,
            CancellationToken cancellationToken = default
        )
        {
            var (rented, length) = await ReadStreamToBufferAsync(input, cancellationToken).ConfigureAwait(false);
            try
            {
                return DecryptToUtf8Bytes(rented.AsSpan(0, length), writerOptions);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        /// <summary>
        /// Asynchronously reads SparkBuffer data from <paramref name="input"/> and streams UTF-8 JSON to <paramref name="output"/>.
        /// </summary>
        public static async ValueTask DecryptToStreamAsync(
            Stream input,
            Stream output,
            CancellationToken cancellationToken = default
        )
        {
            var (rented, length) = await ReadStreamToBufferAsync(input, cancellationToken).ConfigureAwait(false);
            try
            {
                var instance = Pool.Get();
                try
                {
                    await using var writer = new Utf8JsonWriter(output, WriterOptions);
                    instance.DecryptToWriter(rented.AsSpan(0, length), writer);
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    Pool.Return(instance);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        /// <summary>
        /// Decrypts SparkBuffer data from BinaryReader and returns JSON string representation.
        /// </summary>
        public string DecryptCore(BinaryReader binaryReader)
        {
            Stream stream = binaryReader.BaseStream;
            if (stream is MemoryStream ms && ms.TryGetBuffer(out var seg) && ms.Position == 0)
            {
                return DecryptSpanToString(seg.AsSpan());
            }

            var (rented, length) = ReadStreamToBuffer(stream);
            try
            {
                return DecryptSpanToString(rented.AsSpan(0, length));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        private string DecryptSpanToString(ReadOnlySpan<byte> data)
        {
            var buffer = new ArrayBufferWriter<byte>(Math.Max(1024, data.Length * 2));
            using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
            {
                DecryptToWriter(data, writer);
                writer.Flush();
            }
            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }

        internal void DecryptToWriter(ReadOnlySpan<byte> data, Utf8JsonWriter writer)
        {
            manager.ClearTypeDefinitions();

            var reader = new SpanReader(data);

            var typeDefOffset = reader.ReadInt32();
            var rootDefOffset = reader.ReadInt32();
            var dataOffset = reader.ReadInt32();

            reader.Position = typeDefOffset;
            ReadTypeDefinitions(ref reader);

            reader.Position = rootDefOffset;
            var rootDef = new BeanType.Field
            {
                type = reader.ReadSparkType(),
                name = reader.ReadNullTerminatedString(),
            };

            if (rootDef.type.IsEnumOrBeanType())
            {
                reader.Align4Bytes();
                rootDef.typeHash = reader.ReadInt32();
            }
            if (rootDef.type == SparkType.Map)
            {
                rootDef.type2 = reader.ReadSparkType();
                rootDef.type3 = reader.ReadSparkType();

                if (rootDef.type2.Value.IsEnumOrBeanType())
                {
                    reader.Align4Bytes();
                    rootDef.typeHash = reader.ReadInt32();
                }
                if (rootDef.type3.Value.IsEnumOrBeanType())
                {
                    reader.Align4Bytes();
                    rootDef.typeHash2 = reader.ReadInt32();
                }
            }

            reader.Position = dataOffset;
            switch (rootDef.type)
            {
                case SparkType.Bean:
                    var rootBeanType = manager.BeanTypeFromHash((int)rootDef.typeHash!);
                    WriteBean(ref reader, writer, rootBeanType);
                    break;
                case SparkType.Map:
                    WriteMap(ref reader, writer, rootDef);
                    break;
                default:
                    throw new NotSupportedException($"Unsupported root type {rootDef.type}");
            }
        }

        /// <summary>
        /// Reads the root definition name from a SparkBuffer without fully parsing it.
        /// </summary>
        public static string GetRootDefinitionName(BinaryReader binaryReader)
        {
            var originalPosition = binaryReader.BaseStream.Position;

            binaryReader.ReadInt32(); // typeDefOffset
            var rootDefOffset = binaryReader.ReadInt32();

            binaryReader.Seek(rootDefOffset);
            binaryReader.ReadSparkType(); // type
            var name = binaryReader.ReadSparkBufferString();

            binaryReader.BaseStream.Position = originalPosition;
            return name;
        }

        /// <summary>
        /// Reads the root definition name from a SparkBuffer span without fully parsing it.
        /// </summary>
        public static string GetRootDefinitionName(ReadOnlySpan<byte> data)
        {
            var reader = new SpanReader(data);
            reader.ReadInt32(); // typeDefOffset
            var rootDefOffset = reader.ReadInt32();

            reader.Position = rootDefOffset;
            reader.ReadSparkType();
            return reader.ReadNullTerminatedString();
        }

        private void ReadTypeDefinitions(ref SpanReader reader)
        {
            var typeDefCount = reader.ReadInt32();
            while (typeDefCount-- > 0)
            {
                var sparkType = reader.ReadSparkType();
                reader.Align4Bytes();

                switch (sparkType)
                {
                    case SparkType.Enum:
                    {
                        var enumType = ReadEnumType(ref reader);
                        manager.AddEnumType(enumType);
                        break;
                    }
                    case SparkType.Bean:
                    {
                        var beanType = ReadBeanType(ref reader);
                        manager.AddBeanType(beanType);
                        break;
                    }
                    default:
#pragma warning disable CA2208
                        throw new ArgumentOutOfRangeException(
                            nameof(sparkType),
                            sparkType.ToString(),
                            "Invalid spark type on type definition section"
                        );
#pragma warning restore CA2208
                }
            }
        }

        private static EnumType ReadEnumType(ref SpanReader reader)
        {
            var typeHash = reader.ReadInt32();
            var name = reader.ReadNullTerminatedString();
            reader.Align4Bytes();
            var enumCount = reader.ReadInt32();
            var enums = new EnumType.EnumItem[enumCount];

            for (int i = 0; i < enums.Length; i++)
            {
                enums[i].name = reader.ReadNullTerminatedString();
                reader.Align4Bytes();
                enums[i].value = reader.ReadInt32();
            }

            return new EnumType { typeHash = typeHash, name = name, enums = enums };
        }

        private static BeanType ReadBeanType(ref SpanReader reader)
        {
            var typeHash = reader.ReadInt32();
            var name = reader.ReadNullTerminatedString();
            reader.Align4Bytes();
            var fieldCount = reader.ReadInt32();
            var fields = new BeanType.Field[fieldCount];

            for (int i = 0; i < fields.Length; i++)
            {
                ref var field = ref fields[i];
                field.name = reader.ReadNullTerminatedString();
                field.type = reader.ReadSparkType();
                switch (field.type)
                {
                    case SparkType.Bool:
                    case SparkType.Byte:
                    case SparkType.Int:
                    case SparkType.Long:
                    case SparkType.Float:
                    case SparkType.Double:
                    case SparkType.String:
                        break;
                    case SparkType.Enum:
                    case SparkType.Bean:
                        reader.Align4Bytes();
                        field.typeHash = reader.ReadInt32();
                        break;
                    case SparkType.Array:
                        field.type2 = reader.ReadSparkType();
                        if (field.type2.Value.IsEnumOrBeanType())
                        {
                            reader.Align4Bytes();
                            field.typeHash = reader.ReadInt32();
                        }
                        break;
                    case SparkType.Map:
                        field.type2 = reader.ReadSparkType();
                        field.type3 = reader.ReadSparkType();
                        if (field.type2.Value.IsEnumOrBeanType())
                        {
                            reader.Align4Bytes();
                            field.typeHash = reader.ReadInt32();
                        }
                        if (field.type3.Value.IsEnumOrBeanType())
                        {
                            reader.Align4Bytes();
                            field.typeHash2 = reader.ReadInt32();
                        }
                        break;
                    default:
                        throw new Exception(
                            $"Unsupported bean field type {field.type} at position {reader.Position}"
                        );
                }
            }

            return new BeanType { typeHash = typeHash, name = name, fields = fields };
        }

        private void WriteMap(
            ref SpanReader reader,
            Utf8JsonWriter writer,
            in BeanType.Field typeDef
        )
        {
            writer.WriteStartObject();

            var kvCount = reader.ReadInt32();
            reader.Position += kvCount * 8;

            Span<byte> numKeyBuf = stackalloc byte[32];

            for (int i = 0; i < kvCount; i++)
            {
                switch (typeDef.type2)
                {
                    case SparkType.String:
                        writer.WritePropertyName(reader.ReadStringOffsetUtf8());
                        break;
                    case SparkType.Int:
                        Utf8Formatter.TryFormat(reader.ReadInt32(), numKeyBuf, out int intLen);
                        writer.WritePropertyName(numKeyBuf[..intLen]);
                        break;
                    case SparkType.Long:
                        Utf8Formatter.TryFormat(reader.ReadLongAligned(), numKeyBuf, out int longLen);
                        writer.WritePropertyName(numKeyBuf[..longLen]);
                        break;
                    default:
                        throw new NotSupportedException($"Unsupported map key type {typeDef.type2}");
                }

                switch (typeDef.type3)
                {
                    case SparkType.Bean:
                        WriteBean(
                            ref reader,
                            writer,
                            manager.BeanTypeFromHash((int)typeDef.typeHash2!),
                            pointer: true
                        );
                        break;
                    case SparkType.String:
                        writer.WriteStringValue(reader.ReadStringOffsetUtf8());
                        break;
                    case SparkType.Int:
                        writer.WriteNumberValue(reader.ReadInt32());
                        break;
                    case SparkType.Float:
                        writer.WriteNumberValue(reader.ReadSingle());
                        break;
                    case SparkType.Enum:
                        WriteEnumValue(
                            ref reader,
                            writer,
                            manager.EnumTypeFromHash(typeDef.typeHash2!.Value)
                        );
                        break;
                    case SparkType.Bool:
                        writer.WriteBooleanValue(reader.ReadBoolAligned());
                        break;
                    case SparkType.Long:
                        writer.WriteNumberValue(reader.ReadLongAligned());
                        break;
                    default:
                        throw new NotSupportedException($"Unsupported map value type {typeDef.type3}");
                }
            }

            writer.WriteEndObject();
        }

        private void WriteBean(
            ref SpanReader reader,
            Utf8JsonWriter writer,
            in BeanType beanType,
            bool pointer = false
        )
        {
            int pointerOrigin = -1;
            if (pointer)
            {
                var beanOffset = reader.ReadInt32();
                if (beanOffset == -1)
                {
                    writer.WriteNullValue();
                    return;
                }

                pointerOrigin = reader.Position;
                reader.Position = beanOffset;
            }

            writer.WriteStartObject();

            var fields = beanType.fields;
            for (int fieldIndex = 0; fieldIndex < fields.Length; fieldIndex++)
            {
                ref readonly var beanField = ref fields[fieldIndex];
                writer.WritePropertyName(beanField.name);

                switch (beanField.type)
                {
                    case SparkType.Array:
                    {
                        var fieldOffset = reader.ReadInt32();
                        if (fieldOffset == -1)
                        {
                            writer.WriteNullValue();
                            continue;
                        }

                        int origin = reader.Position;
                        reader.Position = fieldOffset;

                        writer.WriteStartArray();
                        var itemCount = reader.ReadInt32();
                        while (itemCount-- > 0)
                        {
                            switch (beanField.type2)
                            {
                                case SparkType.String:
                                    writer.WriteStringValue(reader.ReadStringOffsetUtf8());
                                    break;
                                case SparkType.Bean:
                                    WriteBean(
                                        ref reader,
                                        writer,
                                        manager.BeanTypeFromHash((int)beanField.typeHash!),
                                        pointer: true
                                    );
                                    break;
                                case SparkType.Float:
                                    writer.WriteNumberValue(reader.ReadSingle());
                                    break;
                                case SparkType.Long:
                                    writer.WriteNumberValue(reader.ReadLongAligned());
                                    break;
                                case SparkType.Int:
                                case SparkType.Enum:
                                    writer.WriteNumberValue(reader.ReadInt32());
                                    break;
                                case SparkType.Bool:
                                    writer.WriteBooleanValue(reader.ReadBoolean());
                                    break;
                                case SparkType.Double:
                                    writer.WriteNumberValue(reader.ReadDoubleAligned());
                                    break;
                                default:
                                    throw new NotSupportedException(
                                        $"Unsupported array type {beanField.type2} on bean array field, position: {reader.Position}"
                                    );
                            }
                        }
                        writer.WriteEndArray();
                        reader.Position = origin;
                        break;
                    }
                    case SparkType.Int:
                    case SparkType.Enum:
                        writer.WriteNumberValue(reader.ReadInt32());
                        break;
                    case SparkType.Long:
                        writer.WriteNumberValue(reader.ReadLongAligned());
                        break;
                    case SparkType.Float:
                        writer.WriteNumberValue(reader.ReadSingle());
                        break;
                    case SparkType.Double:
                        writer.WriteNumberValue(reader.ReadDoubleAligned());
                        break;
                    case SparkType.String:
                        writer.WriteStringValue(reader.ReadStringOffsetUtf8());
                        break;
                    case SparkType.Bean:
                        WriteBean(
                            ref reader,
                            writer,
                            manager.BeanTypeFromHash((int)beanField.typeHash!),
                            pointer: true
                        );
                        break;
                    case SparkType.Bool:
                        writer.WriteBooleanValue(reader.ReadBoolean());
                        if (
                            fields.Length > fieldIndex + 1
                            && fields[fieldIndex + 1].type != SparkType.Bool
                        )
                            reader.Align4Bytes();
                        break;
                    case SparkType.Map:
                    {
                        var mapOffset = reader.ReadInt32();
                        var mapOrigin = reader.Position;
                        reader.Position = mapOffset;
                        WriteMap(ref reader, writer, beanField);
                        reader.Position = mapOrigin;
                        break;
                    }
                    case SparkType.Byte:
                        throw new Exception(
                            $"Dumping bean field type {beanField.type} isn't supported, position: {reader.Position}"
                        );
                }
            }

            writer.WriteEndObject();

            if (pointerOrigin >= 0)
                reader.Position = pointerOrigin;
        }

        private static void WriteEnumValue(
            ref SpanReader reader,
            Utf8JsonWriter writer,
            in EnumType enumType
        )
        {
            int value = reader.ReadInt32();
            var enums = enumType.enums;
            for (int i = 0; i < enums.Length; i++)
            {
                if (enums[i].value == value)
                {
                    writer.WriteStringValue(enums[i].name);
                    return;
                }
            }

            Span<byte> buf = stackalloc byte[16];
            Utf8Formatter.TryFormat(value, buf, out int written);
            writer.WriteStringValue(buf[..written]);
        }

        private static (byte[] Buffer, int Length) ReadStreamToBuffer(Stream stream)
        {
            if (stream.CanSeek)
            {
                int remaining = checked((int)(stream.Length - stream.Position));
                byte[] rented = ArrayPool<byte>.Shared.Rent(Math.Max(1, remaining));
                try
                {
                    stream.ReadExactly(rented, 0, remaining);
                    return (rented, remaining);
                }
                catch
                {
                    ArrayPool<byte>.Shared.Return(rented);
                    throw;
                }
            }

            byte[] buffer = ArrayPool<byte>.Shared.Rent(8192);
            int total = 0;
            try
            {
                while (true)
                {
                    if (total == buffer.Length)
                    {
                        byte[] next = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, next, 0, total);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = next;
                    }
                    int read = stream.Read(buffer, total, buffer.Length - total);
                    if (read == 0)
                        return (buffer, total);
                    total += read;
                }
            }
            catch
            {
                ArrayPool<byte>.Shared.Return(buffer);
                throw;
            }
        }

        private static async ValueTask<(byte[] Buffer, int Length)> ReadStreamToBufferAsync(
            Stream stream,
            CancellationToken cancellationToken
        )
        {
            if (stream.CanSeek)
            {
                int remaining = checked((int)(stream.Length - stream.Position));
                byte[] rented = ArrayPool<byte>.Shared.Rent(Math.Max(1, remaining));
                try
                {
                    await stream.ReadExactlyAsync(rented.AsMemory(0, remaining), cancellationToken).ConfigureAwait(false);
                    return (rented, remaining);
                }
                catch
                {
                    ArrayPool<byte>.Shared.Return(rented);
                    throw;
                }
            }

            byte[] buffer = ArrayPool<byte>.Shared.Rent(8192);
            int total = 0;
            try
            {
                while (true)
                {
                    if (total == buffer.Length)
                    {
                        byte[] next = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, next, 0, total);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = next;
                    }
                    int read = await stream
                        .ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0)
                        return (buffer, total);
                    total += read;
                }
            }
            catch
            {
                ArrayPool<byte>.Shared.Return(buffer);
                throw;
            }
        }

        private ref struct SpanReader(ReadOnlySpan<byte> data)
        {
            private readonly ReadOnlySpan<byte> _data = data;
            public int Position = 0;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public byte ReadByte() => _data[Position++];

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool ReadBoolean() => _data[Position++] != 0;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public SparkType ReadSparkType() => (SparkType)_data[Position++];

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public int ReadInt32()
            {
                int val = BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(Position, 4));
                Position += 4;
                return val;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public long ReadInt64()
            {
                long val = BinaryPrimitives.ReadInt64LittleEndian(_data.Slice(Position, 8));
                Position += 8;
                return val;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public float ReadSingle()
            {
                float val = BinaryPrimitives.ReadSingleLittleEndian(_data.Slice(Position, 4));
                Position += 4;
                return val;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double ReadDouble()
            {
                double val = BinaryPrimitives.ReadDoubleLittleEndian(_data.Slice(Position, 8));
                Position += 8;
                return val;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Align4Bytes()
            {
                Position = (Position + 3) & ~3;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Align8Bytes()
            {
                Position = (Position + 7) & ~7;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool ReadBoolAligned()
            {
                bool val = _data[Position++] != 0;
                Align4Bytes();
                return val;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public long ReadLongAligned()
            {
                Align8Bytes();
                return ReadInt64();
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double ReadDoubleAligned()
            {
                Align8Bytes();
                return ReadDouble();
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public ReadOnlySpan<byte> ReadNullTerminatedUtf8()
            {
                ReadOnlySpan<byte> slice = _data[Position..];
                int len = slice.IndexOf((byte)0);
                if (len < 0)
                    throw new EndOfStreamException("Unterminated SparkBuffer string");
                Position += len + 1;
                return slice[..len];
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public string ReadNullTerminatedString()
            {
                var utf8 = ReadNullTerminatedUtf8();
                return utf8.IsEmpty ? string.Empty : Encoding.UTF8.GetString(utf8);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public ReadOnlySpan<byte> ReadStringOffsetUtf8()
            {
                int stringOffset = ReadInt32();
                if (stringOffset == -1)
                    return ReadOnlySpan<byte>.Empty;

                ReadOnlySpan<byte> slice = _data[stringOffset..];
                int len = slice.IndexOf((byte)0);
                if (len < 0)
                    throw new EndOfStreamException("Unterminated SparkBuffer string");
                return slice[..len];
            }
        }
    }
}
