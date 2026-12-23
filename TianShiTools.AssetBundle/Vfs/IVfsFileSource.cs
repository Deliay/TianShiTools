namespace TianShiTools.AssetBundle.Vfs;

/// <summary>
/// Abstraction over the storage backing VFS blocks (e.g. local disk or CDN HTTP Range streams).
/// </summary>
public interface IVfsFileSource
{
    /// <summary>
    /// Display/diagnostic identifier for this source (e.g. root directory path or CDN base URL).
    /// </summary>
    string SourceName { get; }

    /// <summary>
    /// Returns the available VFS block directory/hash names (e.g. "42A8FCA6").
    /// </summary>
    IReadOnlyList<string> GetBlockHashes();

    /// <summary>
    /// Asynchronously returns the available VFS block directory/hash names.
    /// </summary>
    ValueTask<IReadOnlyList<string>> GetBlockHashesAsync(CancellationToken cancellationToken = default)
        => ValueTask.FromResult(GetBlockHashes());

    /// <summary>
    /// Synchronously reads all bytes of a file within a VFS block (typically the block's <c>.blc</c> file).
    /// </summary>
    byte[] ReadAllBytes(string blockHash, string fileName);

    /// <summary>
    /// Asynchronously reads all bytes of a file within a VFS block (typically the block's <c>.blc</c> file).
    /// </summary>
    Task<byte[]> ReadAllBytesAsync(string blockHash, string fileName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a seekable read-only stream for the full file within a VFS block (e.g. a <c>.chk</c> file).
    /// </summary>
    Stream OpenReadStream(string blockHash, string fileName);

    /// <summary>
    /// Opens a seekable read-only stream scoped to the byte range
    /// [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="length"/>)
    /// of a file within a VFS block. The returned stream is 0-based with <see cref="Stream.Length"/>
    /// equal to <paramref name="length"/>.
    /// Returns <see langword="null"/> if the source prefers callers to seek on
    /// <see cref="OpenReadStream(string, string)"/> directly.
    /// </summary>
    Stream? TryOpenReadSlice(string blockHash, string fileName, long offset, long length) => null;

    /// <summary>
    /// Opens a forward-only sequential read stream for the byte range
    /// [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="length"/>)
    /// in a single request without small-chunk range buffering or intermediate range caching.
    /// Returns <see langword="null"/> if the source has no specialized sequential reader.
    /// </summary>
    Task<Stream?> TryOpenSequentialSliceAsync(
        string blockHash,
        string fileName,
        long offset,
        long length,
        CancellationToken cancellationToken = default) => Task.FromResult<Stream?>(null);
}
