namespace BydTools.VFS;

/// <summary>
/// Abstraction for VFS block extraction operations.
/// </summary>
public interface IVFSDumper
{
    /// <summary>
    /// Dumps files from a VFS block type to the specified output directory.
    /// </summary>
    void DumpAssetByType(string streamingAssetsPath, EVFSBlockType dumpAssetType, string outputDir);

    /// <summary>
    /// Asynchronously dumps files from a VFS block type to the specified output directory.
    /// </summary>
    Task DumpAssetByTypeAsync(
        string streamingAssetsPath,
        EVFSBlockType dumpAssetType,
        string outputDir,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        DumpAssetByType(streamingAssetsPath, dumpAssetType, outputDir);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Scans all subdirectories under the VFS path and prints block declaration info.
    /// </summary>
    void DebugScanBlocks(string streamingAssetsPath);
}
