using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Text.Json;
using BydTools.VFS;
using BydTools.VFS.Pck;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.AssetBundle.Vfs.Pck;
using TianShiTools.Database.Common.Endfield.Audio;
using VgmSharp;
using WwiseParserLib.Structures.Chunks;
using WwiseParserLib.Structures.Objects.HIRC;
using WwiseParserLib.Structures.SoundBanks;

namespace TianShiTools.Database.Direct.Api.Endfield;

public record DirectVfsAudioPck(EVFSBlockType Block, string Path, PckContent Content);

public record DirectBankResult(ulong Id, EVFSBlockType Block, string Path, EntryType Type, List<ulong> ChildIds);

/// <summary>
/// Lightweight, table-free audio PCK manager for Direct API.
/// Indexes PCK headers from CDN VFS blocks in parallel and provides raw PCK/WEM/BNK extraction
/// using single-GET buffered entry reads.
/// </summary>
public sealed class DirectAudioManager(VfsDirectory vfs, ILogger<DirectAudioManager> logger)
{
    private sealed record AudioIndexState(
        DirectVfsAudioPck[] AllPcks,
        FrozenDictionary<ulong, DirectVfsAudioPck[]> HashToPcks)
    {
        public static readonly AudioIndexState Empty = new([], FrozenDictionary<ulong, DirectVfsAudioPck[]>.Empty);
    }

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

    public static IReadOnlyCollection<EVFSBlockType> AudioBlockTypes => KnownAudioBlocks;

    private static readonly SoundBankChunkType[] AllChunkTypes = Enum.GetValues<SoundBankChunkType>();

    private AudioIndexState _state = AudioIndexState.Empty;
    private MapBgmResolver.MasterMusicBankIndex? _masterMusicBankIndex;
    private MapBgmResolver.SpaceshipMusicBankIndex? _spaceshipBankIndex;
    private readonly SemaphoreSlim _masterMusicBankLock = new(1, 1);
    private readonly SemaphoreSlim _spaceshipBankLock = new(1, 1);
    private readonly ConcurrentDictionary<string, JsonDocument?> _tableJsonCache = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _tableLoadLock = new(1, 1);

    private static void AddToListDict<TKey, TValue>(Dictionary<TKey, List<TValue>> dict, TKey key, TValue value)
        where TKey : notnull
    {
        if (dict.TryGetValue(key, out var list))
        {
            list.Add(value);
        }
        else
        {
            dict.Add(key, [value]);
        }
    }

    private static int GetPckPriority(EVFSBlockType block, string path)
    {
        if (block == EVFSBlockType.HotfixAudio) return 0;
        var fileName = Path.GetFileName(path);
        if (fileName.StartsWith("sub_", StringComparison.OrdinalIgnoreCase)) return 1;
        return 2;
    }

    private static AudioIndexState BuildState(DirectVfsAudioPck[] pcks)
    {
        var hashDict = new Dictionary<ulong, List<DirectVfsAudioPck>>();
        foreach (var pck in pcks)
        {
            foreach (var entry in pck.Content.Entries)
            {
                AddToListDict(hashDict, entry.FileId, pck);
            }
        }

        return new AudioIndexState(
            pcks,
            hashDict.ToFrozenDictionary(
                kv => kv.Key,
                kv => kv.Value.OrderBy(static p => GetPckPriority(p.Block, p.Path)).ToArray()));
    }

    public void Reset()
    {
        Volatile.Write(ref _state, AudioIndexState.Empty);
        _masterMusicBankIndex = null;
        _spaceshipBankIndex = null;
        foreach (var (_, doc) in _tableJsonCache)
            doc?.Dispose();
        _tableJsonCache.Clear();
    }

    public byte[] SerializeIndex()
    {
        var snapshot = Volatile.Read(ref _state);
        return JsonSerializer.SerializeToUtf8Bytes(snapshot.AllPcks);
    }

    public bool TryHydrateFromJson(byte[] jsonBytes)
    {
        try
        {
            var pcks = JsonSerializer.Deserialize<DirectVfsAudioPck[]>(jsonBytes);
            if (pcks is null)
                return false;

            var newState = BuildState(pcks);
            Volatile.Write(ref _state, newState);
            logger.LogInformation("Hydrated {pckCount} audio PCK files with {hashCount} unique audio hashes from cache",
                newState.AllPcks.Length, newState.HashToPcks.Count);
            return true;
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Failed to deserialize cached audio PCK index JSON.");
            return false;
        }
    }

    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        await vfs.EnsureBlocksLoadedAsync(KnownAudioBlocks, cancellationToken).ConfigureAwait(false);

        var allPcks = new List<DirectVfsAudioPck>();

        var audioBlocks = vfs.BlockTypes.Where(KnownAudioBlocks.Contains).ToArray();
        var blockTasks = audioBlocks.Select(async blockType =>
        {
            var list = new List<DirectVfsAudioPck>();
            await foreach (var (path, content) in vfs[blockType].ParseAudioPckFromBlockAsync(cancellationToken)
                               .WithCancellation(cancellationToken))
            {
                list.Add(new DirectVfsAudioPck(blockType, path, content));
            }
            return list;
        });

        var results = await Task.WhenAll(blockTasks).ConfigureAwait(false);
        foreach (var blockPcks in results)
        {
            allPcks.AddRange(blockPcks);
        }

        var newState = BuildState(allPcks.ToArray());
        Volatile.Write(ref _state, newState);

        logger.LogInformation("Indexed {pckCount} audio PCK files with {hashCount} unique audio hashes",
            newState.AllPcks.Length, newState.HashToPcks.Count);
    }

    public async ValueTask<Stream?> TryGetWemToMp3Async(ulong hash, CancellationToken cancellationToken = default)
    {
        var state = Volatile.Read(ref _state);
        if (!state.HashToPcks.TryGetValue(hash, out var pcks)) return null;

        foreach (var vfsAudioPck in pcks)
        {
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(vfsAudioPck.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            // Buffer the full PCK entry in 1 async Range GET before peeking & decoding via libvgmstream
            await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
                vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted, cancellationToken).ConfigureAwait(false);

            if (buffered.Length < 4) return null;

            var entryType = buffered.PeekPckEntryType();
            if (entryType != EntryType.Wem) return null;

            try
            {
                return await WemExtractor.DecodeToAsync(buffered, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (VgmStreamException ex)
            {
                logger.LogWarning(ex, "Audio hash {hash} in {block}:{path} is not a valid WEM stream",
                    hash, vfsAudioPck.Block, vfsAudioPck.Path);
                return null;
            }
        }

        return null;
    }

    public async ValueTask<List<SoundBankChunk>?> TryGetBankChunksAsync(ulong hash, CancellationToken cancellationToken = default)
    {
        var state = Volatile.Read(ref _state);
        if (!state.HashToPcks.TryGetValue(hash, out var pcks)) return null;

        foreach (var vfsAudioPck in pcks)
        {
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(vfsAudioPck.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
                vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted, cancellationToken).ConfigureAwait(false);

            var entryType = buffered.PeekPckEntryType();
            if (entryType != EntryType.Bank) return null;

            var sb = new InMemorySoundBank(buffered.ToArray());
            var chunks = new List<SoundBankChunk>();
            foreach (var soundBankChunkType in AllChunkTypes)
            {
                if (sb.GetChunk(soundBankChunkType) is { } chunk)
                    chunks.Add(chunk);
            }

            return chunks;
        }

        return null;
    }

    public async ValueTask<List<DirectBankResult>> FindHashAsync(ulong hash, HashSet<ulong> history, CancellationToken cancellationToken = default)
    {
        var results = new List<DirectBankResult>();
        await FindHashCoreAsync(hash, history, results, cancellationToken).ConfigureAwait(false);
        return results;
    }

    private async ValueTask FindHashCoreAsync(ulong hash, HashSet<ulong> history, List<DirectBankResult> results, CancellationToken cancellationToken)
    {
        if (!history.Add(hash)) return;
        var state = Volatile.Read(ref _state);
        if (!state.HashToPcks.TryGetValue(hash, out var pcks)) return;

        foreach (var vfsAudioPck in pcks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(vfsAudioPck.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
                vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted, cancellationToken).ConfigureAwait(false);

            var entryType = buffered.PeekPckEntryType();
            if (entryType == EntryType.Bank)
            {
                var sb = new InMemorySoundBank(buffered.ToArray());
                List<ulong> treeEventIds = [];
                if (sb.GetChunk(SoundBankChunkType.HIRC) is SoundBankHierarchyChunk hierarchy)
                {
                    foreach (var hierarchyObject in hierarchy.Objects)
                    {
                        switch (hierarchyObject)
                        {
                            case Event hierarchyEvent:
                                foreach (var a in hierarchyEvent.ActionIds) treeEventIds.Add(a);
                                break;
                            case EventAction hierarchyEventAction:
                                if (hierarchyEventAction.ObjectId > 0) treeEventIds.Add(hierarchyEventAction.ObjectId);
                                if (hierarchyEventAction.StateId > 0) treeEventIds.Add(hierarchyEventAction.StateId);
                                if (hierarchyEventAction.GroupId > 0) treeEventIds.Add(hierarchyEventAction.GroupId);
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
                            case MusicPlaylistContainer playlistContainer:
                                treeEventIds.AddRange(playlistContainer.Playlist.SegmentId);
                                break;
                            case MusicObject musicObject:
                                foreach (var a in musicObject.ChildIds) treeEventIds.Add(a);
                                break;
                        }
                    }

                    foreach (var hircSubTrack in treeEventIds)
                    {
                        await FindHashCoreAsync(hircSubTrack, history, results, cancellationToken).ConfigureAwait(false);
                    }
                }

                results.Add(new DirectBankResult(hash, vfsAudioPck.Block, vfsAudioPck.Path, EntryType.Bank, treeEventIds));
            }
            else
            {
                results.Add(new DirectBankResult(hash, vfsAudioPck.Block, vfsAudioPck.Path, entryType, []));
            }
        }
    }

    public async ValueTask<MemoryStream?> TryExtractRawBankAsync(ulong hash, CancellationToken cancellationToken = default)
    {
        var state = Volatile.Read(ref _state);
        if (!state.HashToPcks.TryGetValue(hash, out var pcks)) return null;

        foreach (var vfsAudioPck in pcks)
        {
            var vfsBlock = await vfs.EnsureBlockLoadedAsync(vfsAudioPck.Block, cancellationToken).ConfigureAwait(false);
            if (vfsBlock is null) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            return await vfsBlock.OpenBufferedPckFileStreamAsync(
                vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    public IEnumerable<ulong> EnumerableBankIds(int page = 0, int pageSize = 1000)
    {
        var safePage = Math.Max(0, page);
        var safePageSize = Math.Clamp(pageSize, 1, 1000);
        return Volatile.Read(ref _state).AllPcks.SelectMany(p => p.Content.Entries.Select(e => e.FileId))
            .Skip(safePage * safePageSize)
            .Take(safePageSize);
    }

    private async ValueTask<JsonElement?> TryGetTableRootAsync(string tableName, CancellationToken cancellationToken)
    {
        if (_tableJsonCache.TryGetValue(tableName, out var cached))
            return cached?.RootElement;

        await _tableLoadLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_tableJsonCache.TryGetValue(tableName, out cached))
                return cached?.RootElement;

            var tableBlock = await vfs.EnsureBlockLoadedAsync(EVFSBlockType.Table, cancellationToken).ConfigureAwait(false);
            if (tableBlock is null || !tableBlock.TryGetFile($"Data/TableCfg/{tableName}.bytes", out var vfsFile))
            {
                _tableJsonCache[tableName] = null;
                return null;
            }

            var utf8Bytes = await tableBlock.ExtractAsSparkBufferUtf8Async(vfsFile, default(JsonWriterOptions), cancellationToken)
                .ConfigureAwait(false);
            var doc = JsonDocument.Parse(utf8Bytes);
            _tableJsonCache[tableName] = doc;
            return doc.RootElement;
        }
        finally
        {
            _tableLoadLock.Release();
        }
    }

    private async ValueTask<MapBgmResolver.MasterMusicBankIndex?> GetOrLoadMasterMusicBankAsync(CancellationToken cancellationToken)
    {
        if (_masterMusicBankIndex is { } cached) return cached;

        await _masterMusicBankLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_masterMusicBankIndex is { } alreadyLoaded) return alreadyLoaded;
            var chunks = await TryGetBankChunksAsync(MapBgmResolver.MasterMusicBankId, cancellationToken).ConfigureAwait(false);
            var index = MapBgmResolver.BuildMasterBankIndex(chunks);
            _masterMusicBankIndex = index;
            return index;
        }
        finally
        {
            _masterMusicBankLock.Release();
        }
    }

    private async ValueTask<MapBgmResolver.SpaceshipMusicBankIndex?> GetOrLoadSpaceshipMusicBankAsync(CancellationToken cancellationToken)
    {
        if (_spaceshipBankIndex is { } cached) return cached;

        await _spaceshipBankLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_spaceshipBankIndex is { } alreadyLoaded) return alreadyLoaded;
            var chunks = await TryGetBankChunksAsync(MapBgmResolver.SpaceshipMusicPlayBankId, cancellationToken).ConfigureAwait(false);
            var index = MapBgmResolver.BuildSpaceshipBankIndex(chunks);
            _spaceshipBankIndex = index;
            return index;
        }
        finally
        {
            _spaceshipBankLock.Release();
        }
    }

    private async ValueTask<Func<string, string?>> CreateI18nResolverAsync(string locale, CancellationToken cancellationToken)
    {
        var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
        var i18nRoot = await TryGetTableRootAsync($"I18nTextTable_{normalizedLocale}", cancellationToken).ConfigureAwait(false);
        if (i18nRoot is not { ValueKind: JsonValueKind.Object } obj)
            return static _ => null;

        return key => obj.TryGetProperty(key, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString()
            : null;
    }

    public async ValueTask<ulong?> ResolveSpaceshipMusicWemIdAsync(string itemId, CancellationToken cancellationToken = default)
    {
        var spaceshipTable = await TryGetTableRootAsync("SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        if (spaceshipTable is not { ValueKind: JsonValueKind.Object } table
            || !table.TryGetProperty(itemId, out var entry)
            || entry.ValueKind != JsonValueKind.Object
            || !entry.TryGetProperty("musicEvent"u8, out var evProp)
            || evProp.GetString() is not { Length: > 0 } musicEvent)
        {
            return null;
        }

        var bank = await GetOrLoadSpaceshipMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
        return await MapBgmResolver.ResolveSpaceshipMusicWemIdAsync(bank, masterBank, musicEvent, TryGetBankChunksAsync, cancellationToken)
            .ConfigureAwait(false);
    }

    public async ValueTask<bool> HasSpaceshipMusicAsync(string itemId, CancellationToken cancellationToken = default)
        => (await ResolveSpaceshipMusicWemIdAsync(itemId, cancellationToken).ConfigureAwait(false)).HasValue;

    public async ValueTask<Stream?> TryGetSpaceshipMusicMp3Async(string itemId, CancellationToken cancellationToken = default)
        => await ResolveSpaceshipMusicWemIdAsync(itemId, cancellationToken).ConfigureAwait(false) is { } wemId
            ? await TryGetWemToMp3Async(wemId, cancellationToken).ConfigureAwait(false)
            : null;

    public async ValueTask<List<SpaceshipMusicInfo>> GetSpaceshipMusicListAsync(
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var spaceshipBank = await GetOrLoadSpaceshipMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var spaceshipTable = await TryGetTableRootAsync("SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        var itemTable = await TryGetTableRootAsync("ItemTable", cancellationToken).ConfigureAwait(false);
        var resolveI18n = await CreateI18nResolverAsync(locale, cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetSpaceshipMusicListAsync(
            spaceshipBank,
            masterBank,
            spaceshipTable,
            itemTable,
            resolveI18n,
            TryGetBankChunksAsync,
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<List<MapBgmSummary>> GetMapBgmSummariesAsync(
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var spaceshipBank = await GetOrLoadSpaceshipMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var audioLevelTable = await TryGetTableRootAsync("AudioLevel", cancellationToken).ConfigureAwait(false);
        var audioCueTable = await TryGetTableRootAsync("AudioCueTable", cancellationToken).ConfigureAwait(false);
        var levelDescTable = await TryGetTableRootAsync("LevelDescTable", cancellationToken).ConfigureAwait(false);
        var spaceshipTable = await TryGetTableRootAsync("SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        var itemTable = await TryGetTableRootAsync("ItemTable", cancellationToken).ConfigureAwait(false);
        var resolveI18n = await CreateI18nResolverAsync(locale, cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetAllMapBgmSummariesAsync(
            masterBank,
            spaceshipBank,
            audioLevelTable,
            audioCueTable,
            levelDescTable,
            spaceshipTable,
            itemTable,
            resolveI18n,
            TryGetBankChunksAsync,
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<MapBgmDetail?> GetMapBgmDetailAsync(
        string levelId,
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var spaceshipBank = await GetOrLoadSpaceshipMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var audioLevelTable = await TryGetTableRootAsync("AudioLevel", cancellationToken).ConfigureAwait(false);
        var audioCueTable = await TryGetTableRootAsync("AudioCueTable", cancellationToken).ConfigureAwait(false);
        var levelDescTable = await TryGetTableRootAsync("LevelDescTable", cancellationToken).ConfigureAwait(false);
        var spaceshipTable = await TryGetTableRootAsync("SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        var itemTable = await TryGetTableRootAsync("ItemTable", cancellationToken).ConfigureAwait(false);
        var resolveI18n = await CreateI18nResolverAsync(locale, cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetMapBgmDetailAsync(
            levelId,
            masterBank,
            spaceshipBank,
            audioLevelTable,
            audioCueTable,
            levelDescTable,
            spaceshipTable,
            itemTable,
            resolveI18n,
            TryGetBankChunksAsync,
            cancellationToken).ConfigureAwait(false);
    }
}
