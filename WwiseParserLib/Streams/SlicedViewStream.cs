using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace WwiseParserLib.Streams
{
    /// <summary>
    /// A read-only view over a bounded region of an underlying <see cref="Stream"/>.
    /// <para>The view exposes its own <see cref="Position"/> and <see cref="Length"/>,
    /// relative to the start of the bounded region.</para>
    /// <para>Disposing the view does NOT dispose the underlying stream.</para>
    /// </summary>
    public sealed class SlicedViewStream : Stream
    {
        private readonly Stream _underlying;
        private readonly long _offset;
        private readonly long _length;
        private long _position;

        /// <summary>
        /// Creates a view over <paramref name="underlying"/> starting at
        /// <paramref name="offset"/> and spanning up to <paramref name="length"/> bytes.
        /// </summary>
        /// <param name="underlying">The stream to wrap. It will not be disposed by this view.</param>
        /// <param name="offset">The start of the bounded region, relative to the underlying stream.</param>
        /// <param name="length">The length of the bounded region.</param>
        public SlicedViewStream(Stream underlying, long offset, long length)
        {
            _underlying = underlying ?? throw new ArgumentNullException(nameof(underlying));
            if (offset < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            _offset = offset;
            _length = Math.Min(length, Math.Max(underlying.Length - offset, 0));
        }

        public override bool CanRead => _underlying.CanRead;

        public override bool CanSeek => _underlying.CanSeek;

        public override bool CanWrite => _underlying.CanWrite;

        public override bool CanTimeout => _underlying.CanTimeout;

        /// <summary>
        /// The length of the bounded region, in bytes.
        /// </summary>
        public override long Length => _length;

        /// <summary>
        /// The position within the bounded region, relative to its start.
        /// </summary>
        public override long Position
        {
            get => _position;
            set
            {
                if (value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                _position = value;
            }
        }

        public override int ReadTimeout
        {
            get => _underlying.ReadTimeout;
            set => _underlying.ReadTimeout = value;
        }

        public override int WriteTimeout
        {
            get => _underlying.WriteTimeout;
            set => _underlying.WriteTimeout = value;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var newPosition = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };

            if (newPosition < 0)
            {
                throw new IOException("Attempted to seek before the start of the stream.");
            }

            _position = newPosition;
            return _position;
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException("Cannot resize a bounded view.");
        }

        public override void Flush()
        {
            if (!CanWrite)
            {
                throw new NotSupportedException();
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var clamped = (int)Math.Min(count, _length - _position);
            if (clamped <= 0)
            {
                return 0;
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            var read = _underlying.Read(buffer, offset, clamped);
            _position += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var clamped = (int)Math.Min(buffer.Length, _length - _position);
            if (clamped <= 0)
            {
                return 0;
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            var read = _underlying.Read(buffer.Slice(0, clamped));
            _position += read;
            return read;
        }

        public override int ReadByte()
        {
            if (_position >= _length)
            {
                return -1;
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            var value = _underlying.ReadByte();
            if (value >= 0)
            {
                _position++;
            }

            return value;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (!CanWrite)
            {
                throw new NotSupportedException();
            }

            if (_length - _position < count)
            {
                throw new NotSupportedException("Attempted to write past the end of the view.");
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            _underlying.Write(buffer, offset, count);
            _position += count;
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (!CanWrite)
            {
                throw new NotSupportedException();
            }

            if (_length - _position < buffer.Length)
            {
                throw new NotSupportedException("Attempted to write past the end of the view.");
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            _underlying.Write(buffer);
            _position += buffer.Length;
        }

        public override void WriteByte(byte value)
        {
            if (!CanWrite)
            {
                throw new NotSupportedException();
            }

            if (_position >= _length)
            {
                throw new NotSupportedException("Attempted to write past the end of the view.");
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            _underlying.WriteByte(value);
            _position++;
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            var clamped = (int)Math.Min(count, _length - _position);
            if (clamped <= 0)
            {
                return 0;
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            var read = await _underlying.ReadAsync(buffer, offset, clamped, cancellationToken).ConfigureAwait(false);
            _position += read;
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var clamped = (int)Math.Min(buffer.Length, _length - _position);
            if (clamped <= 0)
            {
                return 0;
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            var read = await _underlying.ReadAsync(buffer.Slice(0, clamped), cancellationToken).ConfigureAwait(false);
            _position += read;
            return read;
        }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (!CanWrite)
            {
                throw new NotSupportedException();
            }

            if (_length - _position < count)
            {
                throw new NotSupportedException("Attempted to write past the end of the view.");
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            await _underlying.WriteAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false);
            _position += count;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!CanWrite)
            {
                throw new NotSupportedException();
            }

            if (_length - _position < buffer.Length)
            {
                throw new NotSupportedException("Attempted to write past the end of the view.");
            }

            _underlying.Seek(_offset + _position, SeekOrigin.Begin);
            await _underlying.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            _position += buffer.Length;
        }

        protected override void Dispose(bool disposing)
        {
            // Intentionally do not dispose the underlying stream.
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            // Intentionally do not dispose the underlying stream.
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
