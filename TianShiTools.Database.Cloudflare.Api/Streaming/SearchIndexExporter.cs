using System.Text;
using System.Text.Json;
using TianShiTools.Database.Cloudflare.Api.Indexing;
using TianShiTools.Database.Cloudflare.Api.Storage;

namespace TianShiTools.Database.Cloudflare.Api.Streaming;

public sealed record SearchIndexI18nFile(string Locale, string Key);

public sealed record SearchIndexManifest(
    string Version,
    List<SearchIndexI18nFile> I18nFiles,
    List<string> RefFiles);

/// <summary>
/// Streams I18n tables and DataTable reference paths into chunked NDJSON files in R2
/// (<c>v/{version}/search-index/*.ndjson</c>) so Cloudflare Workflows can ingest them
/// directly into Cloudflare D1 (SQLite FTS5) with zero container memory pressure.
/// </summary>
public sealed class SearchIndexExporter(
    R2StorageService r2,
    ILogger<SearchIndexExporter> logger)
{
    private const int MaxLinesPerChunk = 10_000;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<SearchIndexManifest?> ExportSearchIndexAsync(
        string version,
        string[] locales,
        string[] dataTableNames,
        Func<string, CancellationToken, Task<R2StreamResult?>> openTableStreamAsync,
        CancellationToken cancellationToken = default)
    {
        if (!r2.IsEnabled)
            return null;

        var i18nFiles = new List<SearchIndexI18nFile>();
        var refFiles = new List<string>();
        var knownI18nIds = new HashSet<long>();

        // 1. Stream each I18n locale table -> chunked NDJSON ([id, text]) + collect valid i18n IDs
        foreach (var locale in locales)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var streamResult = await openTableStreamAsync($"I18nTextTable_{locale}", cancellationToken)
                .ConfigureAwait(false);
            if (streamResult is null) continue;

            var part = 0;
            var lineCount = 0;
            var spill = r2.CreateSpillStream("tianshi-d1-i18n-");

            try
            {
                await using (streamResult.Content.ConfigureAwait(false))
                {
                    await foreach (var (idKey, text) in StreamingJsonProcessor.EnumerateTopLevelStringPairsAsync(
                                       streamResult.Content, cancellationToken))
                    {
                        if (string.IsNullOrEmpty(text) || !long.TryParse(idKey, out var id) || id == 0)
                            continue;

                        knownI18nIds.Add(id);

                        WriteI18nNdjsonLine(spill, id, text);
                        lineCount++;

                        if (lineCount >= MaxLinesPerChunk)
                        {
                            var key = await FlushChunkAsync(version, $"i18n-{locale}-{part:D3}.ndjson", spill, cancellationToken)
                                .ConfigureAwait(false);
                            i18nFiles.Add(new SearchIndexI18nFile(locale, key));
                            part++;
                            lineCount = 0;
                            await spill.DisposeAsync().ConfigureAwait(false);
                            spill = r2.CreateSpillStream("tianshi-d1-i18n-");
                        }
                    }
                }

                if (lineCount > 0)
                {
                    var key = await FlushChunkAsync(version, $"i18n-{locale}-{part:D3}.ndjson", spill, cancellationToken)
                        .ConfigureAwait(false);
                    i18nFiles.Add(new SearchIndexI18nFile(locale, key));
                }
            }
            finally
            {
                await spill.DisposeAsync().ConfigureAwait(false);
            }
        }

        // 2. Stream each DataTable -> collect (id, tableName, jsonPath) where id is a known I18n ID
        if (knownI18nIds.Count > 0)
        {
            var refPart = 0;
            var refLineCount = 0;
            var spill = r2.CreateSpillStream("tianshi-d1-refs-");
            var perTableMatches = new List<CloudflareI18nSearchResult>(256);

            try
            {
                foreach (var tableName in dataTableNames)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var tableResult = await openTableStreamAsync(tableName, cancellationToken).ConfigureAwait(false);
                    if (tableResult is null) continue;

                    perTableMatches.Clear();
                    await using (tableResult.Content.ConfigureAwait(false))
                    {
                        await StreamingJsonProcessor.SearchI18nIdsInTableAsync(
                            tableResult.Content, tableName, knownI18nIds, perTableMatches, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    foreach (var match in perTableMatches)
                    {
                        WriteRefNdjsonLine(spill, match.Id, match.Table, match.Path);
                        refLineCount++;

                        if (refLineCount >= MaxLinesPerChunk)
                        {
                            var key = await FlushChunkAsync(version, $"refs-{refPart:D3}.ndjson", spill, cancellationToken)
                                .ConfigureAwait(false);
                            refFiles.Add(key);
                            refPart++;
                            refLineCount = 0;
                            await spill.DisposeAsync().ConfigureAwait(false);
                            spill = r2.CreateSpillStream("tianshi-d1-refs-");
                        }
                    }
                }

                if (refLineCount > 0)
                {
                    var key = await FlushChunkAsync(version, $"refs-{refPart:D3}.ndjson", spill, cancellationToken)
                        .ConfigureAwait(false);
                    refFiles.Add(key);
                }
            }
            finally
            {
                await spill.DisposeAsync().ConfigureAwait(false);
            }
        }

        var manifest = new SearchIndexManifest(version, i18nFiles, refFiles);
        var manifestKey = r2.BuildVersionedKey(version, "search-index", "manifest.json");
        await r2.PutBytesAsync(
            manifestKey,
            JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions),
            "application/json",
            cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Exported D1 search index for {version}: {i18nChunks} i18n chunks ({uniqueIds} IDs), {refChunks} ref chunks.",
            version, i18nFiles.Count, knownI18nIds.Count, refFiles.Count);

        return manifest;
    }

    private async Task<string> FlushChunkAsync(
        string version,
        string fileName,
        SpillToDiskStream spill,
        CancellationToken cancellationToken)
    {
        spill.Position = 0;
        var key = r2.BuildVersionedKey(version, "search-index", fileName);
        await r2.PutStreamAsync(key, spill, "application/x-ndjson", cancellationToken).ConfigureAwait(false);
        return key;
    }

    private static void WriteI18nNdjsonLine(Stream output, long id, string text)
    {
        using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();
        writer.WriteNumberValue(id);
        writer.WriteStringValue(text);
        writer.WriteEndArray();
        writer.Flush();
        output.WriteByte((byte)'\n');
    }

    private static void WriteRefNdjsonLine(Stream output, long id, string tableName, string path)
    {
        using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();
        writer.WriteNumberValue(id);
        writer.WriteStringValue(tableName);
        writer.WriteStringValue(path);
        writer.WriteEndArray();
        writer.Flush();
        output.WriteByte((byte)'\n');
    }
}
