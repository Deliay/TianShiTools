namespace BydTools.VFS.PostProcessors;

/// <summary>
/// Post-processes extracted VFS file data before writing to disk.
/// Implementations handle format-specific decryption/conversion (e.g. SparkBuffer → JSON, Lua decryption).
/// </summary>
public interface IPostProcessor
{
    /// <summary>
    /// Attempts to post-process the file data.
    /// </summary>
    /// <param name="data">Raw file bytes extracted from a VFS chunk.</param>
    /// <param name="outputPath">Target output path (may be changed by the processor).</param>
    /// <returns><c>true</c> if the file was handled and written; <c>false</c> to fall back to raw write.</returns>
    bool TryProcess(byte[] data, string outputPath);

    /// <summary>
    /// Asynchronously attempts to post-process the file data.
    /// </summary>
    ValueTask<bool> TryProcessAsync(
        byte[] data,
        string outputPath,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(TryProcess(data, outputPath));
    }
}

public interface IPostProcessorWithVFSInfo
{
    bool TryProcess(VFBlockMainInfo block, FVFBlockChunkInfo chunk, FVFBlockFileInfo vfFile, byte[] data, string outputPath);

    ValueTask<bool> TryProcessAsync(
        VFBlockMainInfo block,
        FVFBlockChunkInfo chunk,
        FVFBlockFileInfo vfFile,
        byte[] data,
        string outputPath,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(TryProcess(block, chunk, vfFile, data, outputPath));
    }
}
