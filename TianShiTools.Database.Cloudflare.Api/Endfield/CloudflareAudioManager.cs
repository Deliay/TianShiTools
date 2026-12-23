using System.Collections.Frozen;
using System.Text.Json;
using BydTools.VFS;
using BydTools.VFS.Pck;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.AssetBundle.Vfs.Pck;
using TianShiTools.Database.Cloudflare.Api.Indexing;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Cloudflare.Api.Streaming;
using TianShiTools.Database.Common.Endfield.Audio;
using VgmSharp;
using WwiseParserLib.Structures.Chunks;
using WwiseParserLib.Structures.Objects.HIRC;
using WwiseParserLib.Structures.SoundBanks;

namespace TianShiTools.Database.Cloudflare.Api.Endfield;

public record CloudflareBankResult(ulong Id, EVFSBlockType Block, string Path, EntryType Type, List<ulong> ChildIds);

/// <summary>
/// Low-memory audio manager for Cloudflare Containers:
/// - Queries sharded R2 indexes (<c>v/{version}/audio/hash-shards/</c> &amp; <c>dialog-shards/</c>) on demand
///   instead of pinning all PCK headers and giant JSON tables in RAM.
/// - Decodes WEM directly into <see cref="SpillToDiskStream"/> (no LOH <c>byte[]</c> copies).
/// - Disposes temporary <see cref="JsonDocument"/> instances immediately after use.
/// </summary>
public sealed class CloudflareAudioManager(
    VfsDirectory vfs,
    R2StorageService r2,
    ShardedIndexService shardedIndex,
    CloudflareTableService tables,
    ILogger<CloudflareAudioManager> logger)
{
    private static readonly FrozenSet<EVFSBlockType> KnownAudioBlocks = FrozenSet.ToFrozenSet(
    [
        EVFSBlockType.Audio,
        EVFSBlockType.InitAudio,
        EVFSBlockType.HotfixAudio,
        EVFSBlockType.AuditAudio,
        EVFSBlockType.AudioChinese,
        EVFSBlockType.AudioEnglish,
        EVFSBlockType.AudioJapanese,
        EVFSBlockType.AudioKorean,
    ]);

    private static readonly SoundBankChunkType[] AllChunkTypes = Enum.GetValues<SoundBankChunkType>();

    private static string? ResolveInferredLanguage(EVFSBlockType block, string path) => block switch
    {
        EVFSBlockType.AudioChinese => "chinese",
        EVFSBlockType.AudioEnglish => "english",
        EVFSBlockType.AudioJapanese => "japanese",
        EVFSBlockType.AudioKorean => "korean",
        EVFSBlockType.HotfixAudio => ResolveLanguageFromFileName(path),
        _ => null,
    };

    private static string? ResolveLanguageFromFileName(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path);
        if (fileName.Contains("chinese", StringComparison.OrdinalIgnoreCase)) return "chinese";
        if (fileName.Contains("english", StringComparison.OrdinalIgnoreCase)) return "english";
        if (fileName.Contains("japanese", StringComparison.OrdinalIgnoreCase)) return "japanese";
        if (fileName.Contains("korean", StringComparison.OrdinalIgnoreCase)) return "korean";
        return null;
    }

    private static int GetPckPriority(EVFSBlockType block, string path)
    {
        if (block == EVFSBlockType.HotfixAudio) return 0;
        var fileName = Path.GetFileName(path);
        if (fileName.StartsWith("sub_", StringComparison.OrdinalIgnoreCase)) return 1;
        return 2;
    }

    /// <summary>
    /// Scans all audio PCK headers from CDN VFS blocks (bounded concurrency) and uploads sharded R2 lookup indexes,
    /// then drops the transient PCK list so nothing remains pinned in RAM.
    /// </summary>
    public async Task BuildAndUploadAudioShardsAsync(string version, CancellationToken cancellationToken = default)
    {
        await vfs.EnsureBlocksLoadedAsync(KnownAudioBlocks, cancellationToken).ConfigureAwait(false);

        var allPcks = new List<(EVFSBlockType Block, string Path, PckContent Content, string[] Languages)>();
        var languageCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var audioBlocks = vfs.BlockTypes.Where(KnownAudioBlocks.Contains).ToArray();

        foreach (var blockType in audioBlocks)
        {
            await foreach (var (path, content) in vfs[blockType].ParseAudioPckFromBlockAsync(4, cancellationToken)
                               .WithCancellation(cancellationToken))
            {
                var langs = new HashSet<string>(StringComparer.Ordinal);
                foreach (var l in content.Languages) langs.Add(l.Name);
                if (ResolveInferredLanguage(blockType, path) is { } inferred) langs.Add(inferred);

                foreach (var l in langs)
                    languageCounts[l] = languageCounts.GetValueOrDefault(l) + 1;

                allPcks.Add((blockType, path, content, langs.ToArray()));
            }
        }

        allPcks.Sort(static (a, b) => GetPckPriority(a.Block, a.Path).CompareTo(GetPckPriority(b.Block, b.Path)));
        var supportedLanguages = languageCounts.Where(kv => kv.Value > 1).Select(kv => kv.Key).OrderBy(static l => l, StringComparer.Ordinal).ToArray();

        await shardedIndex.BuildAndUploadAudioShardsAsync(version, allPcks, supportedLanguages, cancellationToken)
            .ConfigureAwait(false);

        logger.LogInformation("Built sharded audio R2 index for version {version} from {count} PCK files.",
            version, allPcks.Count);
    }

    public async Task<string[]> GetLanguagesAsync(string version, CancellationToken cancellationToken = default)
    {
        var bytes = await r2.TryGetBytesAsync(r2.BuildVersionedKey(version, "audio", "languages.json"), cancellationToken)
            .ConfigureAwait(false);
        if (bytes is not null)
        {
            var langs = JsonSerializer.Deserialize<string[]>(bytes);
            if (langs is not null) return langs;
        }

        await BuildAndUploadAudioShardsAsync(version, cancellationToken).ConfigureAwait(false);
        bytes = await r2.TryGetBytesAsync(r2.BuildVersionedKey(version, "audio", "languages.json"), cancellationToken)
            .ConfigureAwait(false);
        return bytes is not null ? (JsonSerializer.Deserialize<string[]>(bytes) ?? []) : [];
    }

    private async Task<List<AudioHashShardEntry>?> LookupHashEntriesAsync(
        string version,
        ulong hash,
        CancellationToken cancellationToken)
    {
        var entries = await shardedIndex.TryGetAudioEntriesFromShardAsync(version, hash, cancellationToken)
            .ConfigureAwait(false);
        if (entries is not null)
            return entries;

        // If shards were not prebuilt yet for this version, check whether languages.json exists
        if (!await r2.ExistsAsync(r2.BuildVersionedKey(version, "audio", "languages.json"), cancellationToken).ConfigureAwait(false))
        {
            await BuildAndUploadAudioShardsAsync(version, cancellationToken).ConfigureAwait(false);
            return await shardedIndex.TryGetAudioEntriesFromShardAsync(version, hash, cancellationToken)
                .ConfigureAwait(false);
        }

        return null;
    }

    private static PckFileEntry ToPckEntry(ulong hash, AudioHashShardEntry entry)
        => new(hash, entry.Size, entry.Offset, entry.LanguageId, entry.SectorType);

    public async ValueTask<SpillToDiskStream?> TryGetWemToMp3StreamAsync(
        string version,
        ulong hash,
        CancellationToken cancellationToken = default)
    {
        var entries = await LookupHashEntriesAsync(version, hash, cancellationToken).ConfigureAwait(false);
        if (entries is null || entries.Count == 0) return null;

        foreach (var entry in entries)
        {
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(entry.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null || !vfsBlock.TryGetFile(entry.PckPath, out var vfsFileInfo)) continue;

            await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
                vfsFileInfo, ToPckEntry(hash, entry), entry.Encrypted, cancellationToken).ConfigureAwait(false);

            if (buffered.Length < 4 || buffered.PeekPckEntryType() != EntryType.Wem)
                return null;

            var spill = r2.CreateSpillStream("tianshi-mp3-");
            try
            {
                await Task.Run(() => WemExtractor.DecodeTo(buffered, spill), cancellationToken).ConfigureAwait(false);
                spill.Position = 0;
                return spill;
            }
            catch (VgmStreamException ex)
            {
                await spill.DisposeAsync().ConfigureAwait(false);
                logger.LogWarning(ex, "Audio hash {hash} in {block}:{path} is not a valid WEM stream",
                    hash, entry.Block, entry.PckPath);
                return null;
            }
            catch
            {
                await spill.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        return null;
    }

    public async ValueTask<List<SoundBankChunk>?> TryGetBankChunksAsync(
        string version,
        ulong hash,
        CancellationToken cancellationToken = default)
    {
        var entries = await LookupHashEntriesAsync(version, hash, cancellationToken).ConfigureAwait(false);
        if (entries is null || entries.Count == 0) return null;

        foreach (var entry in entries)
        {
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(entry.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null || !vfsBlock.TryGetFile(entry.PckPath, out var vfsFileInfo)) continue;

            await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
                vfsFileInfo, ToPckEntry(hash, entry), entry.Encrypted, cancellationToken).ConfigureAwait(false);

            if (buffered.Length < 4 || buffered.PeekPckEntryType() != EntryType.Bank)
                return null;

            var sb = new InMemorySoundBank(buffered.ToArray());
            var chunks = new List<SoundBankChunk>();
            foreach (var chunkType in AllChunkTypes)
            {
                if (sb.GetChunk(chunkType) is { } chunk)
                    chunks.Add(chunk);
            }
            return chunks;
        }

        return null;
    }

    public async ValueTask<SpillToDiskStream?> TryExtractRawBankStreamAsync(
        string version,
        ulong hash,
        CancellationToken cancellationToken = default)
    {
        var entries = await LookupHashEntriesAsync(version, hash, cancellationToken).ConfigureAwait(false);
        if (entries is null || entries.Count == 0) return null;

        foreach (var entry in entries)
        {
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(entry.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null || !vfsBlock.TryGetFile(entry.PckPath, out var vfsFileInfo)) continue;

            await using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, ToPckEntry(hash, entry), entry.Encrypted);
            var spill = r2.CreateSpillStream("tianshi-bnk-");
            try
            {
                await pckStream.CopyToAsync(spill, 64 * 1024, cancellationToken).ConfigureAwait(false);
                spill.Position = 0;
                return spill;
            }
            catch
            {
                await spill.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        return null;
    }

    public async ValueTask<List<CloudflareBankResult>> FindHashAsync(
        string version,
        ulong hash,
        HashSet<ulong> history,
        CancellationToken cancellationToken = default)
    {
        var results = new List<CloudflareBankResult>();
        await FindHashCoreAsync(version, hash, history, results, cancellationToken).ConfigureAwait(false);
        return results;
    }

    private async ValueTask FindHashCoreAsync(
        string version,
        ulong hash,
        HashSet<ulong> history,
        List<CloudflareBankResult> results,
        CancellationToken cancellationToken)
    {
        if (!history.Add(hash)) return;
        var entries = await LookupHashEntriesAsync(version, hash, cancellationToken).ConfigureAwait(false);
        if (entries is null || entries.Count == 0) return;

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(entry.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null || !vfsBlock.TryGetFile(entry.PckPath, out var vfsFileInfo)) continue;

            await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
                vfsFileInfo, ToPckEntry(hash, entry), entry.Encrypted, cancellationToken).ConfigureAwait(false);

            var entryType = buffered.PeekPckEntryType();
            if (entryType == EntryType.Bank)
            {
                var sb = new InMemorySoundBank(buffered.ToArray());
                List<ulong> treeEventIds = [];
                if (sb.GetChunk(SoundBankChunkType.HIRC) is SoundBankHierarchyChunk hierarchy)
                {
                    foreach (var obj in hierarchy.Objects)
                    {
                        switch (obj)
                        {
                            case Event e:
                                foreach (var a in e.ActionIds) treeEventIds.Add(a);
                                break;
                            case EventAction ea:
                                if (ea.ObjectId > 0) treeEventIds.Add(ea.ObjectId);
                                if (ea.StateId > 0) treeEventIds.Add(ea.StateId);
                                if (ea.GroupId > 0) treeEventIds.Add(ea.GroupId);
                                break;
                            case MusicTrack track:
                                if (track.ChildIds is not null)
                                    foreach (var a in track.ChildIds) treeEventIds.Add(a);
                                if (track.Sounds is not null)
                                {
                                    foreach (var s in track.Sounds)
                                    {
                                        if (s.ChildIds is not null)
                                            foreach (var a in s.ChildIds) treeEventIds.Add(a);
                                        treeEventIds.Add(s.AudioId);
                                    }
                                }
                                break;
                            case MusicPlaylistContainer playlist:
                                treeEventIds.AddRange(playlist.Playlist.SegmentId);
                                break;
                            case MusicObject musicObject:
                                foreach (var a in musicObject.ChildIds) treeEventIds.Add(a);
                                break;
                        }
                    }

                    foreach (var sub in treeEventIds)
                        await FindHashCoreAsync(version, sub, history, results, cancellationToken).ConfigureAwait(false);
                }

                results.Add(new CloudflareBankResult(hash, entry.Block, entry.PckPath, EntryType.Bank, treeEventIds));
            }
            else
            {
                results.Add(new CloudflareBankResult(hash, entry.Block, entry.PckPath, entryType, []));
            }
        }
    }

    public async ValueTask<bool> HasAudioByVoiceIdAsync(
        string version,
        string language,
        string voId,
        CancellationToken cancellationToken = default)
    {
        var path = await ResolveDialogPathAsync(version, voId, cancellationToken).ConfigureAwait(false);
        if (path is null) return false;

        foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
        {
            var entries = await LookupHashEntriesAsync(version, audioHash, cancellationToken).ConfigureAwait(false);
            if (entries is not null && entries.Any(e => e.Languages.Contains(language, StringComparer.OrdinalIgnoreCase)))
                return true;
        }

        return false;
    }

    public async ValueTask<SpillToDiskStream?> TryExtractAudioByVoiceIdAsync(
        string version,
        string language,
        string voId,
        CancellationToken cancellationToken = default)
    {
        var path = await ResolveDialogPathAsync(version, voId, cancellationToken).ConfigureAwait(false);
        if (path is null) return null;
        return await TryExtractAudioFileAsync(version, language, path, null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<SpillToDiskStream?> TryExtractAudioFileAsync(
        string version,
        string language,
        string? path,
        string? voId,
        CancellationToken cancellationToken = default)
    {
        HashSet<ulong>? history = null;
        foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
        {
            var entries = await LookupHashEntriesAsync(version, audioHash, cancellationToken).ConfigureAwait(false);
            if (entries is null) continue;

            foreach (var entry in entries)
            {
                if (!entry.Languages.Contains(language, StringComparer.OrdinalIgnoreCase))
                    continue;

                var vfsBlock = await vfs.EnsureBlockLoadedAsync(entry.Block, cancellationToken).ConfigureAwait(false);
                if (vfsBlock is null || !vfsBlock.TryGetFile(entry.PckPath, out var vfsFileInfo)) continue;

                history ??= [];
                var stream = await TryExtractAudioCoreAsync(version, vfsBlock, vfsFileInfo, audioHash, entry, history, cancellationToken)
                    .ConfigureAwait(false);
                if (stream is not null) return stream;
            }
        }

        return null;
    }

    private async ValueTask<SpillToDiskStream?> TryExtractAudioCoreAsync(
        string version,
        VfsBlock vfsBlock,
        FVFBlockFileInfo pckFile,
        ulong audioHash,
        AudioHashShardEntry entry,
        HashSet<ulong> history,
        CancellationToken cancellationToken)
    {
        if (!history.Add(audioHash)) return null;

        await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
            pckFile, ToPckEntry(audioHash, entry), entry.Encrypted, cancellationToken).ConfigureAwait(false);
        if (buffered.Length < 4) return null;

        var entryType = buffered.PeekPckEntryType();
        if (entryType == EntryType.Wem)
        {
            var spill = r2.CreateSpillStream("tianshi-mp3-");
            try
            {
                await Task.Run(() => WemExtractor.DecodeTo(buffered, spill), cancellationToken).ConfigureAwait(false);
                spill.Position = 0;
                return spill;
            }
            catch (VgmStreamException ex)
            {
                await spill.DisposeAsync().ConfigureAwait(false);
                logger.LogWarning(ex, "Invalid WEM stream for hash {hash}", audioHash);
                return null;
            }
            catch
            {
                await spill.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        if (entryType == EntryType.Bank)
        {
            var sb = new InMemorySoundBank(buffered.ToArray());
            if (sb.GetChunk(SoundBankChunkType.HIRC) is not SoundBankHierarchyChunk hirc) return null;

            var root = hirc.Objects.OfType<Event>().FirstOrDefault(e => e.Id == audioHash);
            if (root is null) return null;
            var action = hirc.Objects.OfType<EventAction>().FirstOrDefault(a => root.ActionIds.Contains(a.Id));
            if (action is null) return null;
            var container = hirc.Objects.OfType<Container>().FirstOrDefault(c => action.ObjectId == c.Id);
            if (container is null) return null;
            var sound = hirc.Objects.OfType<Sound>().FirstOrDefault(s => container.ChildIds.Contains(s.Id));
            if (sound is null) return null;

            return await TryGetWemToMp3StreamAsync(version, sound.AudioId, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    private async Task<string?> ResolveDialogPathAsync(string version, string voId, CancellationToken cancellationToken)
    {
        var fromShard = await shardedIndex.TryGetDialogPathFromShardAsync(version, voId, cancellationToken)
            .ConfigureAwait(false);
        if (fromShard is not null)
            return fromShard;

        var hashKey = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();
        var itemStream = await tables.GetTableKeyStreamAsync(version, "AudioDialog", hashKey, cancellationToken)
            .ConfigureAwait(false);
        if (itemStream is null) return null;

        await using (itemStream.Content.ConfigureAwait(false))
        {
            using var doc = await JsonDocument.ParseAsync(itemStream.Content, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("path"u8, out var pathProp)
                ? pathProp.GetString()
                : null;
        }
    }

    public async ValueTask<ulong?> ResolveSpaceshipMusicWemIdAsync(
        string version,
        string itemId,
        CancellationToken cancellationToken = default)
    {
        var itemResult = await tables.GetTableKeyStreamAsync(version, "SpaceshipMusicTable", itemId, cancellationToken)
            .ConfigureAwait(false);
        if (itemResult is null) return null;

        string? musicEvent;
        await using (itemResult.Content.ConfigureAwait(false))
        {
            using var doc = await JsonDocument.ParseAsync(itemResult.Content, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            musicEvent = doc.RootElement.ValueKind == JsonValueKind.Object
                         && doc.RootElement.TryGetProperty("musicEvent"u8, out var evProp)
                ? evProp.GetString()
                : null;
        }

        if (string.IsNullOrWhiteSpace(musicEvent))
            return null;

        var spaceshipChunks = await TryGetBankChunksAsync(version, MapBgmResolver.SpaceshipMusicPlayBankId, cancellationToken)
            .ConfigureAwait(false);
        var masterChunks = await TryGetBankChunksAsync(version, MapBgmResolver.MasterMusicBankId, cancellationToken)
            .ConfigureAwait(false);

        var spaceshipBank = MapBgmResolver.BuildSpaceshipBankIndex(spaceshipChunks);
        var masterBank = MapBgmResolver.BuildMasterBankIndex(masterChunks);

        return await MapBgmResolver.ResolveSpaceshipMusicWemIdAsync(
            spaceshipBank,
            masterBank,
            musicEvent,
            (id, ct) => TryGetBankChunksAsync(version, id, ct),
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<List<SpaceshipMusicInfo>> GetSpaceshipMusicListAsync(
        string version,
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var spaceshipChunks = await TryGetBankChunksAsync(version, MapBgmResolver.SpaceshipMusicPlayBankId, cancellationToken)
            .ConfigureAwait(false);
        var masterChunks = await TryGetBankChunksAsync(version, MapBgmResolver.MasterMusicBankId, cancellationToken)
            .ConfigureAwait(false);

        using var spaceshipDoc = await LoadTemporaryTableDocAsync(version, "SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        using var itemDoc = await LoadTemporaryTableDocAsync(version, "ItemTable", cancellationToken).ConfigureAwait(false);
        using var i18nDoc = await LoadTemporaryTableDocAsync(version, $"I18nTextTable_{NormalizeLocale(locale)}", cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetSpaceshipMusicListAsync(
            MapBgmResolver.BuildSpaceshipBankIndex(spaceshipChunks),
            MapBgmResolver.BuildMasterBankIndex(masterChunks),
            spaceshipDoc?.RootElement,
            itemDoc?.RootElement,
            CreateTransientI18nResolver(i18nDoc),
            (id, ct) => TryGetBankChunksAsync(version, id, ct),
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<List<MapBgmSummary>> GetMapBgmSummariesAsync(
        string version,
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var masterChunks = await TryGetBankChunksAsync(version, MapBgmResolver.MasterMusicBankId, cancellationToken).ConfigureAwait(false);
        var spaceshipChunks = await TryGetBankChunksAsync(version, MapBgmResolver.SpaceshipMusicPlayBankId, cancellationToken).ConfigureAwait(false);

        using var audioLevelDoc = await LoadTemporaryTableDocAsync(version, "AudioLevel", cancellationToken).ConfigureAwait(false);
        using var audioCueDoc = await LoadTemporaryTableDocAsync(version, "AudioCueTable", cancellationToken).ConfigureAwait(false);
        using var levelDescDoc = await LoadTemporaryTableDocAsync(version, "LevelDescTable", cancellationToken).ConfigureAwait(false);
        using var spaceshipDoc = await LoadTemporaryTableDocAsync(version, "SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        using var itemDoc = await LoadTemporaryTableDocAsync(version, "ItemTable", cancellationToken).ConfigureAwait(false);
        using var i18nDoc = await LoadTemporaryTableDocAsync(version, $"I18nTextTable_{NormalizeLocale(locale)}", cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetAllMapBgmSummariesAsync(
            MapBgmResolver.BuildMasterBankIndex(masterChunks),
            MapBgmResolver.BuildSpaceshipBankIndex(spaceshipChunks),
            audioLevelDoc?.RootElement,
            audioCueDoc?.RootElement,
            levelDescDoc?.RootElement,
            spaceshipDoc?.RootElement,
            itemDoc?.RootElement,
            CreateTransientI18nResolver(i18nDoc),
            (id, ct) => TryGetBankChunksAsync(version, id, ct),
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<MapBgmDetail?> GetMapBgmDetailAsync(
        string version,
        string levelId,
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var masterChunks = await TryGetBankChunksAsync(version, MapBgmResolver.MasterMusicBankId, cancellationToken).ConfigureAwait(false);
        var spaceshipChunks = await TryGetBankChunksAsync(version, MapBgmResolver.SpaceshipMusicPlayBankId, cancellationToken).ConfigureAwait(false);

        using var audioLevelDoc = await LoadTemporaryTableDocAsync(version, "AudioLevel", cancellationToken).ConfigureAwait(false);
        using var audioCueDoc = await LoadTemporaryTableDocAsync(version, "AudioCueTable", cancellationToken).ConfigureAwait(false);
        using var levelDescDoc = await LoadTemporaryTableDocAsync(version, "LevelDescTable", cancellationToken).ConfigureAwait(false);
        using var spaceshipDoc = await LoadTemporaryTableDocAsync(version, "SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        using var itemDoc = await LoadTemporaryTableDocAsync(version, "ItemTable", cancellationToken).ConfigureAwait(false);
        using var i18nDoc = await LoadTemporaryTableDocAsync(version, $"I18nTextTable_{NormalizeLocale(locale)}", cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetMapBgmDetailAsync(
            levelId,
            MapBgmResolver.BuildMasterBankIndex(masterChunks),
            MapBgmResolver.BuildSpaceshipBankIndex(spaceshipChunks),
            audioLevelDoc?.RootElement,
            audioCueDoc?.RootElement,
            levelDescDoc?.RootElement,
            spaceshipDoc?.RootElement,
            itemDoc?.RootElement,
            CreateTransientI18nResolver(i18nDoc),
            (id, ct) => TryGetBankChunksAsync(version, id, ct),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonDocument?> LoadTemporaryTableDocAsync(
        string version,
        string tableName,
        CancellationToken cancellationToken)
    {
        var streamResult = await tables.GetFullTableStreamAsync(version, tableName, cancellationToken)
            .ConfigureAwait(false);
        if (streamResult is null) return null;

        await using (streamResult.Content.ConfigureAwait(false))
        {
            return await JsonDocument.ParseAsync(streamResult.Content, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static Func<string, string?> CreateTransientI18nResolver(JsonDocument? i18nDoc)
    {
        if (i18nDoc is null || i18nDoc.RootElement.ValueKind != JsonValueKind.Object)
            return static _ => null;

        var root = i18nDoc.RootElement;
        return key => root.TryGetProperty(key, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString()
            : null;
    }

    private static string NormalizeLocale(string? locale)
        => string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
}
