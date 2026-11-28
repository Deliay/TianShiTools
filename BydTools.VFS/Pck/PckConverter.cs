using BydTools.Utils;
using BydTools.VFS.Wwise;

namespace BydTools.VFS.Pck;

/// <summary>
/// Extracts audio from PCK archives and converts WEM to WAV via vgmstream,
/// with optional filename mapping via <see cref="PckMapper"/>.
/// </summary>
public class PckConverter
{
    private readonly ILogger _logger;
    private readonly IWemConverter _wemConverter;
    private readonly PckExtractor _extractor;

    public PckConverter(ILogger logger, IWemConverter wemConverter)
        : this(logger, wemConverter, new PckExtractor(logger)) { }

    public PckConverter(ILogger logger, IWemConverter wemConverter, PckExtractor extractor)
    {
        _logger = logger;
        _wemConverter = wemConverter;
        _extractor = extractor;
    }

    /// <summary>
    /// Extracts and converts audio files from a PCK archive.
    /// </summary>
    public void ExtractAndConvert(
        string pckPath,
        string outputDir,
        string mode = "wav",
        PckMapper? mapper = null
    )
    {
        ExtractAndConvertAsync(pckPath, outputDir, mode, mapper).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Asynchronously extracts and converts audio files from a PCK archive.
    /// <list type="bullet">
    ///   <item><b>raw</b> — extract WEM/BNK/PLG without conversion.</item>
    ///   <item><b>wav</b> — convert WEM to WAV via vgmstream; failures kept as WEM.</item>
    /// </list>
    /// </summary>
    public async Task ExtractAndConvertAsync(
        string pckPath,
        string outputDir,
        string mode = "wav",
        PckMapper? mapper = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!File.Exists(pckPath))
            throw new FileNotFoundException("PCK file not found", pckPath);

        Directory.CreateDirectory(outputDir);

        string normalizedMode = mode.ToLowerInvariant();
        if (normalizedMode is not ("raw" or "wav"))
            throw new ArgumentException(
                $"Invalid mode '{mode}'. Must be 'raw' or 'wav'.",
                nameof(mode)
            );

        _logger.Info($"Input:  {pckPath}");
        _logger.Info($"Output: {outputDir}");
        _logger.Info($"Mode:   {normalizedMode}");

        if (normalizedMode == "raw")
        {
            await _extractor.ExtractFiles(pckPath, outputDir, mapper, cancellationToken: cancellationToken).ConfigureAwait(false);
            return;
        }

        await ConvertToWavAsync(pckPath, outputDir, mapper, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask ConvertToWavAsync(
        string pckPath,
        string outputDir,
        PckMapper? mapper,
        CancellationToken cancellationToken
    )
    {
        string tempDir = Path.Combine(outputDir, ".pck_extract");
        Directory.CreateDirectory(tempDir);

        try
        {
            await using var fileStream = new FileStream(
                pckPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 64 * 1024,
                FileOptions.Asynchronous
            );
            var parser = new PckParser(fileStream);
            var content = await parser.ParseAsync(cancellationToken).ConfigureAwait(false);

            var wemJobs = new List<ConvertJob>();
            var plgJobs = new List<CopyJob>();

            foreach (var entry in content.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[] fileData = await parser.GetFileDataAsync(entry, cancellationToken).ConfigureAwait(false);
                if (fileData.Length < 4)
                    continue;

                ReadOnlySpan<byte> magic = fileData.AsSpan(0, 4);

                if (magic.SequenceEqual("BKHD"u8))
                {
                    await CollectBnkWemsAsync(fileData, entry, tempDir, mapper, wemJobs, cancellationToken).ConfigureAwait(false);
                }
                else if (magic.SequenceEqual("RIFF"u8) || magic.SequenceEqual("RIFX"u8))
                {
                    string key = entry.FileId.ToString();
                    string tempPath = Path.Combine(tempDir, $"{key}.wem");
                    await File.WriteAllBytesAsync(tempPath, fileData, cancellationToken).ConfigureAwait(false);

                    WemCodec codec = WemFormatReader.DetectCodec(fileData);
                    string outName = PckExtractor.ResolveOutputName(
                        entry.FileId,
                        mapper,
                        ".wav",
                        content,
                        entry.LanguageId
                    );
                    wemJobs.Add(new ConvertJob(tempPath, outName, codec));
                }
                else if (magic.SequenceEqual("PLUG"u8))
                {
                    string key = entry.FileId.ToString();
                    string tempPath = Path.Combine(tempDir, $"{key}.plg");
                    await File.WriteAllBytesAsync(tempPath, fileData, cancellationToken).ConfigureAwait(false);

                    string outName = PckExtractor.ResolveOutputName(
                        entry.FileId,
                        mapper,
                        ".plg",
                        content,
                        entry.LanguageId
                    );
                    plgJobs.Add(new CopyJob(tempPath, outName));
                }
            }

            _logger.Info($"Found {wemJobs.Count} WEM, {plgJobs.Count} PLG files");

            if (_logger.IsVerboseEnabled)
            {
                var codecGroups = wemJobs.GroupBy(j => j.Codec).OrderByDescending(g => g.Count());
                foreach (var g in codecGroups)
                    _logger.Verbose($"  {WemFormatReader.GetCodecName(g.Key)}: {g.Count()}");

                if (wemJobs.Count > 0)
                    _logger.Verbose("Converting WEM to WAV...");
            }

            int converted = 0,
                failed = 0,
                done = 0,
                lastPercent = -1;
            int total = wemJobs.Count;

            await Parallel.ForEachAsync(
                wemJobs,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount),
                    CancellationToken = cancellationToken,
                },
                async (job, ct) =>
                {
                    string finalPath = Path.Combine(outputDir, job.OutputName);
                    EnsureDirectory(finalPath);

                    try
                    {
                        await _wemConverter.ConvertAsync(job.TempPath, finalPath, ct).ConfigureAwait(false);
                        Interlocked.Increment(ref converted);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        string wemFallback = Path.ChangeExtension(finalPath, ".wem");
                        EnsureDirectory(wemFallback);
                        try
                        {
                            File.Copy(job.TempPath, wemFallback, overwrite: true);
                        }
                        catch { }

                        if (_logger.IsVerboseEnabled)
                        {
                            _logger.Verbose(
                                $"[{WemFormatReader.GetCodecName(job.Codec)}] "
                                    + $"{Path.GetFileName(job.TempPath)}: {ex.Message}"
                            );
                        }
                        Interlocked.Increment(ref failed);
                    }

                    int current = Interlocked.Increment(ref done);
                    int percent = current * 100 / total;
                    if (percent % 10 == 0 && Interlocked.Exchange(ref lastPercent, percent) != percent)
                    {
                        _logger.Verbose($"  Progress: {current}/{total} ({percent}%)");
                    }
                }
            ).ConfigureAwait(false);

            if (plgJobs.Count > 0)
            {
                _logger.Info("Copying PLG files...");
                foreach (var job in plgJobs)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string finalPath = Path.Combine(outputDir, job.OutputName);
                    EnsureDirectory(finalPath);
                    File.Copy(job.TempPath, finalPath, overwrite: true);
                }
            }

            _logger.Info($"Done: {converted} WAV, {failed} failed, {plgJobs.Count} PLG");
        }
        finally
        {
            await CleanupTempDirAsync(tempDir).ConfigureAwait(false);
        }
    }

    private static async ValueTask CollectBnkWemsAsync(
        byte[] bnkData,
        PckFileEntry bankEntry,
        string tempDir,
        PckMapper? mapper,
        List<ConvertJob> wemJobs,
        CancellationToken cancellationToken
    )
    {
        var wemEntries = BnkParser.Parse(bnkData);

        foreach (var wem in wemEntries)
        {
            string key = $"{bankEntry.FileId}_{wem.Id}";
            string tempPath = Path.Combine(tempDir, $"{key}.wem");

            await using (
                var fs = new FileStream(
                    tempPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 4096,
                    FileOptions.Asynchronous
                )
            )
            {
                await fs
                    .WriteAsync(bnkData.AsMemory((int)wem.Offset, (int)wem.Size), cancellationToken)
                    .ConfigureAwait(false);
            }

            WemCodec codec = WemCodec.Unknown;
            if (wem.Size >= 22)
                codec = WemFormatReader.DetectCodec(bnkData.AsSpan((int)wem.Offset, (int)wem.Size));

            string outName = PckExtractor.ResolveBnkWemName(
                bankEntry.FileId,
                wem.Id,
                mapper,
                ".wav"
            );
            wemJobs.Add(new ConvertJob(tempPath, outName, codec));
        }
    }

    private static async ValueTask CleanupTempDirAsync(string tempDir)
    {
        if (!Directory.Exists(tempDir))
            return;

        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 2)
            {
                await Task.Delay(500).ConfigureAwait(false);
            }
            catch
            {
                break;
            }
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(tempDir))
            {
                try
                {
                    File.Delete(file);
                }
                catch { }
            }
            Directory.Delete(tempDir, recursive: true);
        }
        catch { }
    }

    private static void EnsureDirectory(string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (dir != null)
            Directory.CreateDirectory(dir);
    }

    private readonly record struct ConvertJob(string TempPath, string OutputName, WemCodec Codec);

    private readonly record struct CopyJob(string TempPath, string OutputName);
}
