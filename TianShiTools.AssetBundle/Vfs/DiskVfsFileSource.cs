using System.Collections.Concurrent;

namespace TianShiTools.AssetBundle.Vfs;

/// <summary>
/// Local filesystem implementation of <see cref="IVfsFileSource"/>, resolving files
/// from <c>Persistent/VFS</c> with fallback to <c>StreamingAssets/VFS</c>.
/// </summary>
public sealed class DiskVfsFileSource : IVfsFileSource
{
    private readonly ConcurrentDictionary<(string BlockHash, string FileName), string> _resolvedPaths = new();

    public DiskVfsFileSource(string? basePath = null)
    {
        BasePath = basePath ?? Environment.EndfieldDirectory;
    }

    public string BasePath { get; }

    public string SourceName => BasePath;

    public IReadOnlyList<string> GetBlockHashes()
    {
        var vfsDirPersistentPath = Path.Combine(BasePath, "Persistent", "VFS");
        var blockDirs = Directory.GetDirectories(vfsDirPersistentPath);
        var hashes = new string[blockDirs.Length];
        for (var i = 0; i < blockDirs.Length; i++)
        {
            hashes[i] = Path.GetFileName(blockDirs[i]);
        }

        return hashes;
    }

    public string ResolveFilePath(string blockHash, string fileName)
    {
        return _resolvedPaths.GetOrAdd((blockHash, fileName), static (key, basePath) =>
        {
            var persistentPath = Path.Combine(basePath, "Persistent", "VFS", key.BlockHash, key.FileName);
            return File.Exists(persistentPath)
                ? persistentPath
                : Path.Combine(basePath, "StreamingAssets", "VFS", key.BlockHash, key.FileName);
        }, BasePath);
    }

    public byte[] ReadAllBytes(string blockHash, string fileName)
    {
        var filePath = ResolveFilePath(blockHash, fileName);
        if (!File.Exists(filePath))
            throw new FileNotFoundException(filePath);

        return File.ReadAllBytes(filePath);
    }

    public Task<byte[]> ReadAllBytesAsync(string blockHash, string fileName, CancellationToken cancellationToken = default)
    {
        var filePath = ResolveFilePath(blockHash, fileName);
        if (!File.Exists(filePath))
            throw new FileNotFoundException(filePath);

        return File.ReadAllBytesAsync(filePath, cancellationToken);
    }

    public Stream OpenReadStream(string blockHash, string fileName)
    {
        return new FileStream(
            ResolveFilePath(blockHash, fileName),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 65536,
            options: FileOptions.Asynchronous | FileOptions.SequentialScan);
    }
}
