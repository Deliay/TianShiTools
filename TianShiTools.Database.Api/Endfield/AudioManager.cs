using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using BydTools.VFS;
using BydTools.VFS.Pck;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.AssetBundle.Vfs.Pck;
using TianShiTools.Database.Common.Endfield.Audio;
using WwiseParserLib.Structures.Chunks;
using WwiseParserLib.Structures.Objects.HIRC;
using WwiseParserLib.Structures.SoundBanks;

namespace TianShiTools.Database.Api.Endfield;

public class AudioManager(VfsDirectory vfs, TableManager tableManager, ILogger<AudioManager> logger)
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

    private FrozenDictionary<string, VfsAudioPck[]> _languageToPck = FrozenDictionary<string, VfsAudioPck[]>.Empty;
    private FrozenDictionary<ulong, VfsAudioPck[]> _hashToPcks = FrozenDictionary<ulong, VfsAudioPck[]>.Empty;
    private VfsAudioPck[] _allPcks = [];
    private string[] _languages = [];
    private FrozenSet<string> _audioFiles = FrozenSet<string>.Empty;

    public IReadOnlySet<string> AudioFiles => _audioFiles;

    public IEnumerable<string> Languages => _languages;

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

    public void InitializeAudioDialog()
    {
        var table = tableManager.GetGenericTable("AudioDialog");
        PopulateAudioFiles(table);
    }

    public async Task InitializeAudioDialogAsync(CancellationToken cancellationToken = default)
    {
        var table = await tableManager.TryGetGenericTableAsync("AudioDialog", cancellationToken)
            ?? throw new ArgumentOutOfRangeException("AudioDialog");
        PopulateAudioFiles(table);
    }

    private void PopulateAudioFiles(GenericTable table)
    {
        var set = new HashSet<string>(table.Count, StringComparer.Ordinal);
        foreach (var (_, value) in table)
        {
            if (value.TryGetProperty("path"u8, out var pathProp) && pathProp.GetString() is { } path)
            {
                set.Add(path);
            }
        }
        _audioFiles = set.ToFrozenSet(StringComparer.Ordinal);
    }

    private FrozenDictionary<ulong, HIRCObjectBase> _musicBankCache = FrozenDictionary<ulong, HIRCObjectBase>.Empty;
    private MusicSwitchContainer? _musicSwitchContainer;
    private MapBgmResolver.SpaceshipMusicBankIndex? _spaceshipBankIndex;
    private MapBgmResolver.MasterMusicBankIndex? _masterMusicBankIndex;
    private readonly SemaphoreSlim _masterMusicBankLock = new(1, 1);
    private readonly ConcurrentDictionary<string, ulong?> _spaceshipMusicAudioIdCache = new(StringComparer.Ordinal);
    
    private async ValueTask InitializeMusicBankAsync(CancellationToken cancellationToken = default)
    {
        _spaceshipMusicAudioIdCache.Clear();
        _masterMusicBankIndex = null;
        var list = await TryGetBankChunksAsync(PckMapper.ComputeFNV1HashForVoId(MusicPlayBank), cancellationToken);
        if (list is null) return;

        _spaceshipBankIndex = MapBgmResolver.BuildSpaceshipBankIndex(list);
        var bankDict = new Dictionary<ulong, HIRCObjectBase>();
        MusicSwitchContainer? switchContainer = null;
        foreach (var soundBankChunk in list)
        {
            if (soundBankChunk is not SoundBankHierarchyChunk hierarchy) continue;
            foreach (var hircObjectBase in hierarchy.Objects)
            {
                bankDict[hircObjectBase.Id] = hircObjectBase;
                if (switchContainer is null && hircObjectBase is MusicSwitchContainer msc)
                {
                    switchContainer = msc;
                }
            }
        }
        _musicBankCache = bankDict.ToFrozenDictionary();
        _musicSwitchContainer = switchContainer;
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

    private Func<string, string?> CreateI18nResolver(string locale)
    {
        var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
        return key => tableManager.I18nTables.GetTableValue(normalizedLocale, key)?.ToString();
    }

    public async ValueTask<List<SpaceshipMusicInfo>> GetSpaceshipMusicListAsync(
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var spaceshipTable = await tableManager.TryGetGenericTableAsync("SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        var itemTable = await tableManager.TryGetGenericTableAsync("ItemTable", cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetSpaceshipMusicListAsync(
            _spaceshipBankIndex,
            masterBank,
            new MapBgmResolver.TableView(spaceshipTable),
            new MapBgmResolver.TableView(itemTable),
            CreateI18nResolver(locale),
            TryGetBankChunksAsync,
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<List<MapBgmSummary>> GetMapBgmSummariesAsync(
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var audioLevelTable = await tableManager.TryGetGenericTableAsync("AudioLevel", cancellationToken).ConfigureAwait(false);
        var audioCueTable = await tableManager.TryGetGenericTableAsync("AudioCueTable", cancellationToken).ConfigureAwait(false);
        var levelDescTable = await tableManager.TryGetGenericTableAsync("LevelDescTable", cancellationToken).ConfigureAwait(false);
        var spaceshipTable = await tableManager.TryGetGenericTableAsync("SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        var itemTable = await tableManager.TryGetGenericTableAsync("ItemTable", cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetAllMapBgmSummariesAsync(
            masterBank,
            _spaceshipBankIndex,
            new MapBgmResolver.TableView(audioLevelTable),
            new MapBgmResolver.TableView(audioCueTable),
            new MapBgmResolver.TableView(levelDescTable),
            new MapBgmResolver.TableView(spaceshipTable),
            new MapBgmResolver.TableView(itemTable),
            CreateI18nResolver(locale),
            TryGetBankChunksAsync,
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<MapBgmDetail?> GetMapBgmDetailAsync(
        string levelId,
        string locale = "CN",
        CancellationToken cancellationToken = default)
    {
        var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
        var audioLevelTable = await tableManager.TryGetGenericTableAsync("AudioLevel", cancellationToken).ConfigureAwait(false);
        var audioCueTable = await tableManager.TryGetGenericTableAsync("AudioCueTable", cancellationToken).ConfigureAwait(false);
        var levelDescTable = await tableManager.TryGetGenericTableAsync("LevelDescTable", cancellationToken).ConfigureAwait(false);
        var spaceshipTable = await tableManager.TryGetGenericTableAsync("SpaceshipMusicTable", cancellationToken).ConfigureAwait(false);
        var itemTable = await tableManager.TryGetGenericTableAsync("ItemTable", cancellationToken).ConfigureAwait(false);

        return await MapBgmResolver.GetMapBgmDetailAsync(
            levelId,
            masterBank,
            _spaceshipBankIndex,
            new MapBgmResolver.TableView(audioLevelTable),
            new MapBgmResolver.TableView(audioCueTable),
            new MapBgmResolver.TableView(levelDescTable),
            new MapBgmResolver.TableView(spaceshipTable),
            new MapBgmResolver.TableView(itemTable),
            CreateI18nResolver(locale),
            TryGetBankChunksAsync,
            cancellationToken).ConfigureAwait(false);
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

    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        var langDict = new Dictionary<string, List<VfsAudioPck>>(StringComparer.Ordinal);
        var hashDict = new Dictionary<ulong, List<VfsAudioPck>>();
        var allPcks = new List<VfsAudioPck>();
        
        await foreach (var vfsAudioPck in GetAudioPckContentAsync(cancellationToken).WithCancellation(cancellationToken))
        {
            allPcks.Add(vfsAudioPck);
            var pckLanguages = new HashSet<string>(StringComparer.Ordinal);
            foreach (var contentLanguage in vfsAudioPck.Content.Languages)
            {
                pckLanguages.Add(contentLanguage.Name);
            }

            if (ResolveInferredLanguage(vfsAudioPck.Block, vfsAudioPck.Path) is { } inferredLanguage)
            {
                pckLanguages.Add(inferredLanguage);
            }

            foreach (var languageName in pckLanguages)
            {
                logger.LogInformation("Indexing audio package [{block}]:[{lang}] {path}", vfsAudioPck.Block, languageName, vfsAudioPck.Path);
                AddToListDict(langDict, languageName, vfsAudioPck);
            }

            foreach (var entry in vfsAudioPck.Content.Entries)
            {
                AddToListDict(hashDict, entry.FileId, vfsAudioPck);
            }
        }

        _allPcks = allPcks.ToArray();
        _languageToPck = langDict.ToFrozenDictionary(
            kv => kv.Key,
            kv => kv.Value.OrderBy(static p => GetPckPriority(p.Block, p.Path)).ToArray(),
            StringComparer.Ordinal);
        _hashToPcks = hashDict.ToFrozenDictionary(
            kv => kv.Key,
            kv => kv.Value.OrderBy(static p => GetPckPriority(p.Block, p.Path)).ToArray());
        _languages = _languageToPck.Where(p => p.Value.Length > 1).Select(p => p.Key).ToArray();
        await InitializeMusicBankAsync(cancellationToken);
    }
    
    private IAsyncEnumerable<VfsAudioPck> GetAudioPckContentAsync(CancellationToken cancellationToken = default)
    {
        return vfs.BlockTypes.Intersect(KnownAudioBlocks).ToAsyncEnumerable()
            .SelectMany(blockType => vfs[blockType].ParseAudioPckFromBlockAsync(cancellationToken)
                .Select(c => new VfsAudioPck(blockType, c.Item1, c.Item2)));
    }

    public bool HasAudioByVoiceId(string language, string voId)
    {
        var hash = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();
        
        var table = tableManager.GetGenericTable("AudioDialog");
        if (!table.TryGetValue(hash, out var json)
            || !json.TryGetProperty("path"u8, out var pathProperty)
            || pathProperty.GetString() is not { Length: > 0 } path) return false;
        
        if (!_languageToPck.TryGetValue(language, out var pcks) || pcks.Length == 0) return false;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out _)) continue;
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
            {
                if (vfsAudioPck.Content.TryGetEntry(audioHash, out _)) return true;
            }
        }

        return false;
    }
    
    public bool TryExtractAudioByVoiceId(string language, string voId, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        var hash = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();
        
        var table = tableManager.GetGenericTable("AudioDialog");
        if (!table.TryGetValue(hash, out var json)
            || !json.TryGetProperty("path"u8, out var pathProperty)
            || pathProperty.GetString() is not { Length: > 0 } path) return false;

        return TryExtractAudioFile(language, path, null, out data);
    }

    private bool TryExtractHircEventFileCore(PckFileEntry pckEntry, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (!TryGetBankChunks(pckEntry.FileId, out var chunks)) return false;

        SoundBankHierarchyChunk? hircChunk = null;
        foreach (var chunk in chunks)
        {
            if (chunk is SoundBankHierarchyChunk h) { hircChunk = h; break; }
        }
        if (hircChunk is null) return false;

        var hircObjects = hircChunk.Objects;
        // resolve route: event -> action -> container -> source -> media chunk
        Event? root = null;
        foreach (var obj in hircObjects)
        {
            if (obj is Event e && e.Id == pckEntry.FileId) { root = e; break; }
        }
        if (root is null) return false;

        EventAction? action = null;
        foreach (var obj in hircObjects)
        {
            if (obj is EventAction a && root.ActionIds.Contains(a.Id)) { action = a; break; }
        }
        if (action is null) return false;

        Container? container = null;
        foreach (var obj in hircObjects)
        {
            if (obj is Container c && action.ObjectId == c.Id) { container = c; break; }
        }
        if (container is null) return false;

        Sound? sound = null;
        foreach (var obj in hircObjects)
        {
            if (obj is Sound s && container.ChildIds.Contains(s.Id)) { sound = s; break; }
        }
        if (sound is null) return false;
        
        return TryGetWemTo(sound.AudioId, out data);
    }
    
    private bool TryExtractAudioFileCore(
        VfsBlock vfsBlock, 
        in FVFBlockFileInfo pck, 
        VfsAudioPck manifest, 
        PckFileEntry pckEntry,
        HashSet<ulong> history,
        [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (!history.Add(pckEntry.FileId)) return false;
        using var pckStream = vfsBlock.OpenPckFileStream(in pck, pckEntry, manifest.Content.Encrypted);
        Span<byte> magic = stackalloc byte[4];
        pckStream.ReadExactly(magic);
        pckStream.Seek(0, SeekOrigin.Begin);

        if (magic.SequenceEqual("RIFF"u8) || magic.SequenceEqual("RIFX"u8))
        {
            data = WemExtractor.DecodeTo(pckStream);
            return true;
        }

        if (magic.SequenceEqual("BKHD"u8))
        {
            return TryExtractHircEventFileCore(pckEntry, out data);
        }

        logger.LogWarning("Not supported codec: {codec}", Encoding.ASCII.GetString(magic));
        return false;
    }

    private const string MusicPlayBank = MusicPlayPrefix + "play";
    private const string MusicPlayPrefix = "au_music_dijiang_player_";

    private ulong? ResolveSpaceShipMusicAudioId(string itemId)
    {
        return _spaceshipMusicAudioIdCache.GetOrAdd(itemId, id =>
        {
            if (_musicSwitchContainer is null
                || !tableManager.GenericFactory.TryGetGenericValue("SpaceshipMusicTable", out var table)
                || !table.TryGetValue(id, out var musicItem)
                || !musicItem.TryGetProperty("musicEvent"u8, out var musicEventProperty)
                || musicEventProperty.GetString() is not { Length: > 0 } musicEvent) return null;

            var stateHash = PckMapper.ComputeFNV1HashForVoId(musicEvent);

            if (!TryGetBankChunks(stateHash, out var eventChunks)) return null;

            EventAction? action = null;
            foreach (var chunk in eventChunks)
            {
                if (chunk is not SoundBankHierarchyChunk hircChunk) continue;
                foreach (var obj in hircChunk.Objects)
                {
                    if (obj is EventAction a && a.StateId > 0) { action = a; break; }
                }
                if (action is not null) break;
            }
            if (action is null) return null;

            var targetStateId = action.StateId;
            MusicPathEndpoint? state = null;
            foreach (var child in _musicSwitchContainer.Paths.Children)
            {
                if (child is MusicPathEndpoint ep && ep.FromStateOrSwitchId == targetStateId) { state = ep; break; }
            }

            if (state is null
                || !_musicBankCache.TryGetValue(state.AudioId, out var rawMusicObject)
                || rawMusicObject is not MusicPlaylistContainer container
                || container.ChildIds.Length == 0
                || !_musicBankCache.TryGetValue(container.ChildIds[0], out var rawMusicSeg)
                || rawMusicSeg is not MusicSegment segment
                || segment.ChildIds.Length == 0
                || !_musicBankCache.TryGetValue(segment.ChildIds[0], out var rawTrack)
                || rawTrack is not MusicTrack track
                || track.Sounds.Length == 0) return null;

            return track.Sounds[0].AudioId;
        });
    }

    public bool HasSpaceShipMusic(string itemId) => ResolveSpaceShipMusicAudioId(itemId).HasValue;
    
    public bool TryGetSpaceShipMusic(string itemId, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        return ResolveSpaceShipMusicAudioId(itemId) is { } audioId && TryGetWemTo(audioId, out data);
    }
    
    public bool TryExtractAudioFile(string language, string? path, string? voId, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (!_languageToPck.TryGetValue(language, out var pcks) || pcks.Length == 0) return false;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
            {
                if (!vfsAudioPck.Content.TryGetEntry(audioHash, out var pckEntry)) continue;
                if (TryExtractAudioFileCore(vfsBlock, in vfsFileInfo, vfsAudioPck, pckEntry, [], out data)) return true;
            }
        }
        
        return false;
    }

    public record BankResult(ulong Id, EVFSBlockType Block, string Path, EntryType Type, List<ulong> ChildIds);

    public bool TryGetWemTo(ulong hash, [NotNullWhen(true)] out Stream? mp3)
    {
        mp3 = null;
        if (!_hashToPcks.TryGetValue(hash, out var pcks)) return false;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;
            
            using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            var entryType = pckStream.PeekPckEntryType();
            if (!entryType.Equals(EntryType.Wem)) return false;
            
            mp3 = WemExtractor.DecodeTo(pckStream);
            return true;
        }

        return false;
    }
    
    public bool TryGetBankChunks(ulong hash, [NotNullWhen(true)]out List<SoundBankChunk>? chunks)
    {
        chunks = null;
        if (!_hashToPcks.TryGetValue(hash, out var pcks)) return false;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            var entryType = pckStream.PeekPckEntryType();

            if (!entryType.Equals(EntryType.Bank)) return false;
            var sb = new InMemorySoundBank(pckStream.ReadFullPckEntry((int)pckEntry.Size));
            
            chunks = [];
            foreach (var soundBankChunkType in AllChunkTypes)
            {
                if (sb.GetChunk(soundBankChunkType) is {} chunk) chunks.Add(chunk);
            }

            return true;
        }

        return false;
    }
    
    public IEnumerable<BankResult> FindHash(ulong hash, HashSet<ulong> history)
    {
        if (!history.Add(hash)) yield break;
        if (!_hashToPcks.TryGetValue(hash, out var pcks)) yield break;
        
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            var entryType = pckStream.PeekPckEntryType();
            
            if (entryType == EntryType.Bank)
            {
                var sb = new InMemorySoundBank(pckStream.ReadFullPckEntry((int)pckEntry.Size));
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
                        foreach (var bankResult in FindHash(hircSubTrack, history))
                        {
                            yield return bankResult;
                        }
                    }
                }
                yield return new BankResult(hash, vfsAudioPck.Block, vfsAudioPck.Path, EntryType.Bank, treeEventIds);
            }
            else
            {
                yield return new BankResult(hash, vfsAudioPck.Block, vfsAudioPck.Path, entryType, []);
            }
        }
    }

    public bool TryExtractRawBank(ulong hash, HashSet<ulong> history, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        if (!history.Add(hash)) return false;
        if (!_hashToPcks.TryGetValue(hash, out var pcks)) return false;
        
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            stream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);

            return true;
        }

        return false;
    }

    public IEnumerable<ulong> EnumerableBankIds(int page = 0, int pageSize = 1000)
    {
        return _allPcks.SelectMany(p => p.Content.Entries.Select(e => e.FileId))
            .Skip(page * pageSize)
            .Take(Math.Min(1000, pageSize));
    }

    public async ValueTask<bool> HasAudioByVoiceIdAsync(string language, string voId, CancellationToken cancellationToken = default)
    {
        var hash = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();

        var table = await tableManager.TryGetGenericTableAsync("AudioDialog", cancellationToken);
        if (table is null
            || !table.TryGetValue(hash, out var json)
            || !json.TryGetProperty("path"u8, out var pathProperty)
            || pathProperty.GetString() is not { Length: > 0 } path) return false;

        if (!_languageToPck.TryGetValue(language, out var pcks) || pcks.Length == 0) return false;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out _)) continue;
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
            {
                if (vfsAudioPck.Content.TryGetEntry(audioHash, out _)) return true;
            }
        }

        return false;
    }

    public async ValueTask<Stream?> TryExtractAudioByVoiceIdAsync(string language, string voId, CancellationToken cancellationToken = default)
    {
        var hash = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();

        var table = await tableManager.TryGetGenericTableAsync("AudioDialog", cancellationToken);
        if (table is null
            || !table.TryGetValue(hash, out var json)
            || !json.TryGetProperty("path"u8, out var pathProperty)
            || pathProperty.GetString() is not { Length: > 0 } path) return null;

        return await TryExtractAudioFileAsync(language, path, null, cancellationToken);
    }

    public async ValueTask<Stream?> TryExtractAudioFileAsync(string language, string? path, string? voId, CancellationToken cancellationToken = default)
    {
        if (!_languageToPck.TryGetValue(language, out var pcks) || pcks.Length == 0) return null;
        HashSet<ulong>? history = null;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
            {
                if (!vfsAudioPck.Content.TryGetEntry(audioHash, out var pckEntry)) continue;
                history ??= [];
                var data = await TryExtractAudioFileCoreAsync(vfsBlock, vfsFileInfo, vfsAudioPck, pckEntry, history, cancellationToken);
                if (data is not null) return data;
            }
        }

        return null;
    }

    private async ValueTask<Stream?> TryExtractAudioFileCoreAsync(
        VfsBlock vfsBlock,
        FVFBlockFileInfo pck,
        VfsAudioPck manifest,
        PckFileEntry pckEntry,
        HashSet<ulong> history,
        CancellationToken cancellationToken)
    {
        if (!history.Add(pckEntry.FileId)) return null;
        await using var pckStream = vfsBlock.OpenPckFileStream(in pck, pckEntry, manifest.Content.Encrypted);
        var entryType = await pckStream.PeekPckEntryTypeAsync(cancellationToken);

        if (entryType == EntryType.Wem)
        {
            return await WemExtractor.DecodeToAsync(pckStream, cancellationToken: cancellationToken);
        }

        if (entryType == EntryType.Bank)
        {
            return await TryExtractHircEventFileCoreAsync(pckEntry, cancellationToken);
        }

        logger.LogWarning("Not supported codec: {entryType}", entryType);
        return null;
    }

    private async ValueTask<Stream?> TryExtractHircEventFileCoreAsync(PckFileEntry pckEntry, CancellationToken cancellationToken)
    {
        var chunks = await TryGetBankChunksAsync(pckEntry.FileId, cancellationToken);
        if (chunks is null) return null;

        SoundBankHierarchyChunk? hircChunk = null;
        foreach (var chunk in chunks)
        {
            if (chunk is SoundBankHierarchyChunk h) { hircChunk = h; break; }
        }
        if (hircChunk is null) return null;

        var hircObjects = hircChunk.Objects;
        Event? root = null;
        foreach (var obj in hircObjects)
        {
            if (obj is Event e && e.Id == pckEntry.FileId) { root = e; break; }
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

        return await TryGetWemToAsync(sound.AudioId, cancellationToken);
    }

    private async ValueTask<ulong?> ResolveSpaceShipMusicAudioIdAsync(string itemId, CancellationToken cancellationToken)
    {
        if (_spaceshipMusicAudioIdCache.TryGetValue(itemId, out var cached)) return cached;

        ulong? resolved = null;
        var table = await tableManager.TryGetGenericTableAsync("SpaceshipMusicTable", cancellationToken);
        if (table is not null
            && table.TryGetValue(itemId, out var musicItem)
            && musicItem.TryGetProperty("musicEvent"u8, out var musicEventProperty)
            && musicEventProperty.GetString() is { Length: > 0 } musicEvent)
        {
            var masterBank = await GetOrLoadMasterMusicBankAsync(cancellationToken).ConfigureAwait(false);
            resolved = await MapBgmResolver.ResolveSpaceshipMusicWemIdAsync(
                _spaceshipBankIndex,
                masterBank,
                musicEvent,
                TryGetBankChunksAsync,
                cancellationToken).ConfigureAwait(false);
        }

        _spaceshipMusicAudioIdCache[itemId] = resolved;
        return resolved;
    }

    public async ValueTask<bool> HasSpaceShipMusicAsync(string itemId, CancellationToken cancellationToken = default)
        => (await ResolveSpaceShipMusicAudioIdAsync(itemId, cancellationToken)).HasValue;

    public async ValueTask<Stream?> TryGetSpaceShipMusicAsync(string itemId, CancellationToken cancellationToken = default)
        => await ResolveSpaceShipMusicAudioIdAsync(itemId, cancellationToken) is { } audioId
            ? await TryGetWemToAsync(audioId, cancellationToken)
            : null;

    public async ValueTask<Stream?> TryGetWemToAsync(ulong hash, CancellationToken cancellationToken = default)
    {
        if (!_hashToPcks.TryGetValue(hash, out var pcks)) return null;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            await using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            var entryType = await pckStream.PeekPckEntryTypeAsync(cancellationToken);
            if (entryType != EntryType.Wem) return null;

            return await WemExtractor.DecodeToAsync(pckStream, cancellationToken: cancellationToken);
        }

        return null;
    }

    public async ValueTask<List<SoundBankChunk>?> TryGetBankChunksAsync(ulong hash, CancellationToken cancellationToken = default)
    {
        if (!_hashToPcks.TryGetValue(hash, out var pcks)) return null;
        foreach (var vfsAudioPck in pcks)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            await using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            var entryType = await pckStream.PeekPckEntryTypeAsync(cancellationToken);

            if (entryType != EntryType.Bank) return null;
            var rawBank = await pckStream.ReadFullPckEntryAsync((int)pckEntry.Size, cancellationToken);
            var sb = new InMemorySoundBank(rawBank);

            var chunks = new List<SoundBankChunk>();
            foreach (var soundBankChunkType in AllChunkTypes)
            {
                if (sb.GetChunk(soundBankChunkType) is { } chunk) chunks.Add(chunk);
            }

            return chunks;
        }

        return null;
    }

    public async ValueTask<List<BankResult>> FindHashAsync(ulong hash, HashSet<ulong> history, CancellationToken cancellationToken = default)
    {
        var results = new List<BankResult>();
        await FindHashCoreAsync(hash, history, results, cancellationToken);
        return results;
    }

    private async ValueTask FindHashCoreAsync(ulong hash, HashSet<ulong> history, List<BankResult> results, CancellationToken cancellationToken)
    {
        if (!history.Add(hash)) return;
        if (!_hashToPcks.TryGetValue(hash, out var pcks)) return;

        foreach (var vfsAudioPck in pcks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfsBlock.TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            await using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            var entryType = await pckStream.PeekPckEntryTypeAsync(cancellationToken);

            if (entryType == EntryType.Bank)
            {
                var rawBank = await pckStream.ReadFullPckEntryAsync((int)pckEntry.Size, cancellationToken);
                var sb = new InMemorySoundBank(rawBank);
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
                        await FindHashCoreAsync(hircSubTrack, history, results, cancellationToken);
                    }
                }
                results.Add(new BankResult(hash, vfsAudioPck.Block, vfsAudioPck.Path, EntryType.Bank, treeEventIds));
            }
            else
            {
                results.Add(new BankResult(hash, vfsAudioPck.Block, vfsAudioPck.Path, entryType, []));
            }
        }
    }
}

public record VfsAudioPck(EVFSBlockType Block, string Path, PckContent Content);