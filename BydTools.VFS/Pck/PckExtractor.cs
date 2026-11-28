using BydTools.Utils;
using BydTools.VFS.Wwise;

namespace BydTools.VFS.Pck;

/// <summary>
/// Extracts audio files from PCK archives, optionally mapping numeric IDs
/// to human-readable paths via <see cref="PckMapper"/>.
/// </summary>
public class PckExtractor
{
    private readonly ILogger _logger;

    public PckExtractor(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Extracts all files from a PCK archive to <paramref name="outputDir"/>.
    /// BNK entries are expanded to their embedded WEM files.
    /// </summary>
    public async ValueTask ExtractFiles(
        string pckPath,
        string outputDir,
        PckMapper? mapper = null,
        bool extractWem = true,
        bool extractBnk = true,
        bool extractPlg = true,
        CancellationToken cancellationToken = default
    )
    {
        if (!File.Exists(pckPath))
            throw new FileNotFoundException("PCK file not found", pckPath);

        Directory.CreateDirectory(outputDir);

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

        int savedCount = 0;

        foreach (var entry in content.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] fileData = await parser.GetFileDataAsync(entry, cancellationToken).ConfigureAwait(false);
            if (fileData.Length < 4)
                continue;

            ReadOnlySpan<byte> magic = fileData.AsSpan(0, 4);

            if (magic.SequenceEqual("BKHD"u8))
            {
                if (!extractBnk)
                    continue;

                savedCount += await ExtractBnkWemsAsync(fileData, entry, outputDir, mapper, cancellationToken).ConfigureAwait(false);
            }
            else if (magic.SequenceEqual("RIFF"u8) || magic.SequenceEqual("RIFX"u8))
            {
                if (!extractWem)
                    continue;

                string name = ResolveOutputName(
                    entry.FileId,
                    mapper,
                    ".wem",
                    content,
                    entry.LanguageId
                );
                await SaveFileAsync(outputDir, name, fileData, cancellationToken).ConfigureAwait(false);
                savedCount++;
            }
            else if (magic.SequenceEqual("PLUG"u8))
            {
                if (!extractPlg)
                    continue;

                string name = ResolveOutputName(
                    entry.FileId,
                    mapper,
                    ".plg",
                    content,
                    entry.LanguageId
                );
                await SaveFileAsync(outputDir, name, fileData, cancellationToken).ConfigureAwait(false);
                savedCount++;
            }
        }

        _logger.Info($"Extracted {savedCount} files");
    }

    private static async ValueTask<int> ExtractBnkWemsAsync(
        byte[] bnkData,
        PckFileEntry bankEntry,
        string outputDir,
        PckMapper? mapper,
        CancellationToken cancellationToken
    )
    {
        var wemEntries = BnkParser.Parse(bnkData);
        if (wemEntries.Count == 0)
            return 0;

        int count = 0;
        foreach (var wem in wemEntries)
        {
            string name = ResolveBnkWemName(bankEntry.FileId, wem.Id, mapper, ".wem");
            await SaveFileAsync(
                outputDir,
                name,
                bnkData.AsMemory((int)wem.Offset, (int)wem.Size),
                cancellationToken
            ).ConfigureAwait(false);
            count++;
        }

        return count;
    }

    internal static string ResolveOutputName(
        ulong fileId,
        PckMapper? mapper,
        string extension,
        PckContent content,
        uint languageId = 0
    )
    {
        if (TryResolveMapped(fileId.ToString(), mapper, extension, out var resolved))
            return resolved;

        if (languageId != 0 && content.TryGetLanguage(languageId, out var lang))
            return Path.Combine("unmapped", lang.Name, $"{fileId}{extension}");

        return Path.Combine("unmapped", $"{fileId}{extension}");
    }

    internal static string ResolveOutputName(
        ulong fileId,
        PckMapper? mapper,
        string extension,
        IEnumerable<PckLanguage>? languages = null,
        uint languageId = 0
    )
    {
        if (TryResolveMapped(fileId.ToString(), mapper, extension, out var resolved))
            return resolved;

        if (languageId != 0 && languages != null)
        {
            foreach (var lang in languages)
            {
                if (lang.Id == languageId)
                    return Path.Combine("unmapped", lang.Name, $"{fileId}{extension}");
            }
        }

        return Path.Combine("unmapped", $"{fileId}{extension}");
    }

    internal static string ResolveBnkWemName(
        ulong bankFileId,
        uint wemId,
        PckMapper? mapper,
        string extension
    )
    {
        if (TryResolveMapped(wemId.ToString(), mapper, extension, out var resolved))
            return resolved;

        return Path.Combine("unmapped", $"{bankFileId}_{wemId}{extension}");
    }

    private static bool TryResolveMapped(
        string key,
        PckMapper? mapper,
        string extension,
        out string result
    )
    {
        if (mapper != null && mapper.TryGetMappedPath(key, out var mapped))
        {
            result = Path.ChangeExtension(mapped, extension);
            return true;
        }

        result = "";
        return false;
    }

    private static async ValueTask SaveFileAsync(
        string baseDir,
        string relativePath,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken
    )
    {
        string fullPath = Path.Combine(baseDir, relativePath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (dir != null)
            Directory.CreateDirectory(dir);

        await using var fs = new FileStream(
            fullPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous
        );
        await fs.WriteAsync(data, cancellationToken).ConfigureAwait(false);
    }
}
