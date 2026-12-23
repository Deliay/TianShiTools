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
        FrozenDictionary<string, DirectVfsAudioPck[]> LanguageToPck,
        FrozenDictionary<ulong, DirectVfsAudioPck[]> HashToPcks,
        string[] Languages)
    {
        public static readonly AudioIndexState Empty = new(
            [],
            FrozenDictionary<string, DirectVfsAudioPck[]>.Empty,
            FrozenDictionary<ulong, DirectVfsAudioPck[]>.Empty,
            []);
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
    private FrozenSet<string>? _audioDialogFiles;
    private readonly SemaphoreSlim _masterMusicBankLock = new(1, 1);
    private readonly SemaphoreSlim _spaceshipBankLock = new(1, 1);
    private readonly ConcurrentDictionary<string, JsonDocument?> _tableJsonCache = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _tableLoadLock = new(1, 1);

    public IEnumerable<string> Languages => Volatile.Read(ref _state).Languages;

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

    private static string? ResolveInferredLanguage(EVFSBlockType block, string path)
    {
        return block switch
        {
            EVFSBlockType.AudioChinese => "chinese",
            EVFSBlockType.AudioEnglish => "english",
            EVFSBlockType.AudioJapanese => "japanese",
            EVFSBlockType.AudioKorean => "korean",
            EVFSBlockType.HotfixAudio => ResolveLanguageFromFileName(path),
            _ => null,
        };
    }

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

    private static AudioIndexState BuildState(DirectVfsAudioPck[] pcks)
    {
        var langDict = new Dictionary<string, List<DirectVfsAudioPck>>(StringComparer.Ordinal);
        var hashDict = new Dictionary<ulong, List<DirectVfsAudioPck>>();
        foreach (var pck in pcks)
        {
            var pckLanguages = new HashSet<string>(StringComparer.Ordinal);
            foreach (var contentLanguage in pck.Content.Languages)
            {
                pckLanguages.Add(contentLanguage.Name);
            }

            if (ResolveInferredLanguage(pck.Block, pck.Path) is { } inferredLanguage)
            {
                pckLanguages.Add(inferredLanguage);
            }

            foreach (var languageName in pckLanguages)
            {
                AddToListDict(langDict, languageName, pck);
            }

            foreach (var entry in pck.Content.Entries)
            {
                AddToListDict(hashDict, entry.FileId, pck);
            }
        }

        var languageToPck = langDict.ToFrozenDictionary(
            kv => kv.Key,
            kv => kv.Value.OrderBy(static p => GetPckPriority(p.Block, p.Path)).ToArray(),
            StringComparer.Ordinal);
        var hashToPcks = hashDict.ToFrozenDictionary(
            kv => kv.Key,
            kv => kv.Value.OrderBy(static p => GetPckPriority(p.Block, p.Path)).ToArray());
        var languages = languageToPck.Where(p => p.Value.Length > 1).Select(p => p.Key).ToArray();

        return new AudioIndexState(pcks, languageToPck, hashToPcks, languages);
    }

    public void Reset()
    {
        Volatile.Write(ref _state, AudioIndexState.Empty);
        _masterMusicBankIndex = null;
        _spaceshipBankIndex = null;
        _audioDialogFiles = null;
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

    public async ValueTask<IReadOnlySet<string>> GetAudioDialogFilesAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _audioDialogFiles) is { } cached)
            return cached;

        var table = await TryGetTableRootAsync("AudioDialog", cancellationToken).ConfigureAwait(false);
        if (table is not { ValueKind: JsonValueKind.Object } obj)
            return FrozenSet<string>.Empty;

        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in obj.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.Object
                && prop.Value.TryGetProperty("path"u8, out var pathProp)
                && pathProp.GetString() is { } path)
            {
                set.Add(path);
            }
        }

        var frozen = set.ToFrozenSet(StringComparer.Ordinal);
        Volatile.Write(ref _audioDialogFiles, frozen);
        return frozen;
    }

    private async ValueTask<string?> TryResolveDialogPathAsync(string voId, CancellationToken cancellationToken)
    {
        var hash = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();
        var table = await TryGetTableRootAsync("AudioDialog", cancellationToken).ConfigureAwait(false);
        if (table is not { ValueKind: JsonValueKind.Object } obj
            || !obj.TryGetProperty(hash, out var entry)
            || entry.ValueKind != JsonValueKind.Object
            || !entry.TryGetProperty("path"u8, out var pathProp)
            || pathProp.GetString() is not { Length: > 0 } path)
        {
            return null;
        }

        return path;
    }

    public async ValueTask<bool> HasAudioByVoiceIdAsync(string language, string voId, CancellationToken cancellationToken = default)
    {
        var path = await TryResolveDialogPathAsync(voId, cancellationToken).ConfigureAwait(false);
        if (path is null) return false;

        var state = Volatile.Read(ref _state);
        if (!state.LanguageToPck.TryGetValue(language, out var pcks) || pcks.Length == 0) return false;

        foreach (var vfsAudioPck in pcks)
        {
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
            {
                if (vfsAudioPck.Content.TryGetEntry(audioHash, out _)) return true;
            }
        }

        return false;
    }

    public async ValueTask<Stream?> TryExtractAudioByVoiceIdAsync(string language, string voId, CancellationToken cancellationToken = default)
    {
        var path = await TryResolveDialogPathAsync(voId, cancellationToken).ConfigureAwait(false);
        if (path is null) return null;

        return await TryExtractAudioFileAsync(language, path, null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Stream?> TryExtractAudioFileAsync(string language, string? path, string? voId, CancellationToken cancellationToken = default)
    {
        var state = Volatile.Read(ref _state);
        if (!state.LanguageToPck.TryGetValue(language, out var pcks) || pcks.Length == 0) return null;

        HashSet<ulong>? history = null;
        foreach (var vfsAudioPck in pcks)
        {
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
            {
                if (!vfsAudioPck.Content.TryGetEntry(audioHash, out var pckEntry)) continue;

                var vfsBlock = await vfs.EnsureBlockLoadedAsync(vfsAudioPck.Block, cancellationToken).ConfigureAwait(false);
                if (vfsBlock is null) continue;
                if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;

                history ??= [];
                var data = await TryExtractAudioFileCoreAsync(vfsBlock, vfsFileInfo, vfsAudioPck, pckEntry, history, cancellationToken)
                    .ConfigureAwait(false);
                if (data is not null) return data;
            }
        }

        return null;
    }

    private async ValueTask<Stream?> TryExtractAudioFileCoreAsync(
        VfsBlock vfsBlock,
        FVFBlockFileInfo pck,
        DirectVfsAudioPck manifest,
        PckFileEntry pckEntry,
        HashSet<ulong> history,
        CancellationToken cancellationToken)
    {
        if (!history.Add(pckEntry.FileId)) return null;

        await using var buffered = await vfsBlock.OpenBufferedPckFileStreamAsync(
            pck, pckEntry, manifest.Content.Encrypted, cancellationToken).ConfigureAwait(false);

        if (buffered.Length < 4) return null;

        var entryType = buffered.PeekPckEntryType();
        if (entryType == EntryType.Wem)
        {
            try
            {
                return await WemExtractor.DecodeToAsync(buffered, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (VgmStreamException ex)
            {
                logger.LogWarning(ex, "Audio hash {hash} in {block}:{path} is not a valid WEM stream",
                    pckEntry.FileId, manifest.Block, manifest.Path);
                return null;
            }
        }

        if (entryType == EntryType.Bank)
        {
            return await TryExtractHircEventFileCoreAsync(buffered, pckEntry.FileId, cancellationToken)
                .ConfigureAwait(false);
        }

        logger.LogWarning("Not supported codec: {entryType}", entryType);
        return null;
    }

    private async ValueTask<Stream?> TryExtractHircEventFileCoreAsync(
        MemoryStream rawBankStream,
        ulong eventId,
        CancellationToken cancellationToken)
    {
        var sb = new InMemorySoundBank(rawBankStream.ToArray());
        if (sb.GetChunk(SoundBankChunkType.HIRC) is not SoundBankHierarchyChunk hircChunk)
            return null;

        var hircObjects = hircChunk.Objects;
        Event? root = null;
        foreach (var obj in hircObjects)
        {
            if (obj is Event e && e.Id == eventId) { root = e; break; }
        }
        if (root is null) return null;

        EventAction? action = null;
        foreach (var obj in hircObjects)
        {
            if (obj is EventAction a && root.ActionIds.Contains(a.Id)) { action = a; break; }
        }
        if (action is null) return null;

        Container? container = null;
        foreach (var obj in hircObjects)
        {
            if (obj is Container c && action.ObjectId == c.Id) { container = c; break; }
        }
        if (container is null) return null;

        Sound? sound = null;
        foreach (var obj in hircObjects)
        {
            if (obj is Sound s && container.ChildIds.Contains(s.Id)) { sound = s; break; }
        }
        if (sound is null) return null;

        return await TryGetWemToMp3Async(sound.AudioId, cancellationToken).ConfigureAwait(false);
    }
}
