namespace TianShiTools.Database.Cloudflare.Api.Storage;

/// <summary>
/// A seekable read/write stream that starts in a small <see cref="MemoryStream"/> and transparently
/// spills to a <see cref="FileOptions.DeleteOnClose"/> temporary file under <see cref="Path.GetTempPath"/>
/// once written size exceeds <see cref="_thresholdBytes"/>.
/// Prevents large unpacked media/JSON payloads from allocating on the .NET Large Object Heap (LOH)
/// inside memory-constrained Cloudflare Containers (1 GiB RAM / 4 GB Disk).
/// </summary>
public sealed class SpillToDiskStream : Stream
{
    public const int DefaultThresholdBytes = 256 * 1024; // 256 KiB

    private readonly int _thresholdBytes;
    private readonly string _tempPrefix;
    private MemoryStream? _memory;
    private FileStream? _file;
    private bool _disposed;

    public SpillToDiskStream(int thresholdBytes = DefaultThresholdBytes, string tempPrefix = "tianshi-cf-")
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(thresholdBytes, 0);
        _thresholdBytes = thresholdBytes;
        _tempPrefix = tempPrefix;
        _memory = new MemoryStream(Math.Min(thresholdBytes, 32 * 1024));
    }

    public bool HasSpilledToDisk => _file is not null;

    private Stream ActiveStream
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return (Stream?)_file ?? _memory!;
        }
    }

    public override bool CanRead => !_disposed;
    public override bool CanSeek => !_disposed;
    public override bool CanWrite => !_disposed;
    public override long Length => ActiveStream.Length;

    public override long Position
    {
        get => ActiveStream.Position;
        set => ActiveStream.Position = value;
    }

    public override void Flush() => ActiveStream.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken)
        => ActiveStream.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count)
        => ActiveStream.Read(buffer, offset, count);

    public override int Read(Span<byte> buffer)
        => ActiveStream.Read(buffer);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ActiveStream.ReadAsync(buffer, offset, count, cancellationToken);

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => ActiveStream.ReadAsync(buffer, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin)
        => ActiveStream.Seek(offset, origin);

    public override void SetLength(long value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_file is null && value > _thresholdBytes)
        {
            SpillToFileSync();
        }

        ActiveStream.SetLength(value);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureCapacityForWriteSync(count);
        ActiveStream.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureCapacityForWriteSync(buffer.Length);
        ActiveStream.Write(buffer);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_file is null && _memory!.Position + buffer.Length > _thresholdBytes)
        {
            await SpillToFileAsync(cancellationToken).ConfigureAwait(false);
        }

        await ActiveStream.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
    }

    private void EnsureCapacityForWriteSync(int bytesToWrite)
    {
        if (_file is null && _memory!.Position + bytesToWrite > _thresholdBytes)
        {
            SpillToFileSync();
        }
    }

    private FileStream CreateTempFileStream()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{_tempPrefix}{Guid.NewGuid():N}.tmp");
        return new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 64 * 1024,
            options: FileOptions.Asynchronous | FileOptions.DeleteOnClose);
    }

    private void SpillToFileSync()
    {
        var fs = CreateTempFileStream();
        try
        {
            var oldPos = _memory!.Position;
            _memory.Position = 0;
            _memory.CopyTo(fs);
            fs.Position = oldPos;
            _memory.Dispose();
            _memory = null;
            _file = fs;
        }
        catch
        {
            fs.Dispose();
            throw;
        }
    }

    private async ValueTask SpillToFileAsync(CancellationToken cancellationToken)
    {
        var fs = CreateTempFileStream();
        try
        {
            var oldPos = _memory!.Position;
            _memory.Position = 0;
            await _memory.CopyToAsync(fs, cancellationToken).ConfigureAwait(false);
            fs.Position = oldPos;
            await _memory.DisposeAsync().ConfigureAwait(false);
            _memory = null;
            _file = fs;
        }
        catch
        {
            await fs.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            if (disposing)
            {
                _memory?.Dispose();
                _memory = null;
                _file?.Dispose();
                _file = null;
            }
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            if (_memory is not null)
            {
                await _memory.DisposeAsync().ConfigureAwait(false);
                _memory = null;
            }

            if (_file is not null)
            {
                await _file.DisposeAsync().ConfigureAwait(false);
                _file = null;
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }
}
