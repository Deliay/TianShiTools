using System.Diagnostics.CodeAnalysis;
using System.Text;
using BydTools.VFS;
using BydTools.VFS.Pck;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.AssetBundle.Vfs.Pck;
using WwiseParserLib.Structures.Chunks;
using WwiseParserLib.Structures.Objects.HIRC;
using WwiseParserLib.Structures.SoundBanks;

namespace TianShiTools.Database.Api.Endfield;

public class AudioManager(VfsDirectory vfs, TableManager tableManager, ILogger<AudioManager> logger)
{
    private static readonly HashSet<EVFSBlockType> KnownAudioBlocks =
    [
        EVFSBlockType.Audio,
        EVFSBlockType.InitAudio,
        EVFSBlockType.HotfixAudio,
        EVFSBlockType.AuditAudio,
        EVFSBlockType.AudioChinese, 
        EVFSBlockType.AudioEnglish, 
        EVFSBlockType.AudioJapanese, 
        EVFSBlockType.AudioKorean,
    ];

    private readonly Dictionary<string, List<VfsAudioPck>> _languageToPck = [];
    private HashSet<string> _audioFiles = [];

    public HashSet<string> AudioFiles => _audioFiles;

    public IEnumerable<string> Languages => _languageToPck.Where(p => p.Value.Count > 1).Select(p => p.Key);

    private static void AddToListDict<TDic, TKey, TValue>(TDic dict, TKey key, TValue value)
    where TDic : IDictionary<TKey, List<TValue>>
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
        
        _audioFiles = table.Select(kv => kv.Value.GetProperty("path")!.GetString()!).ToHashSet();

    }

    private readonly Dictionary<ulong, HIRCObjectBase> _musicBankCache = new();
    private MusicSwitchContainer MusicSwitchContainer => _musicBankCache.Values.OfType<MusicSwitchContainer>().First();
    
    private void InitializeMusicBank()
    {
        if (!TryGetBankChunks(PckMapper.ComputeFNV1HashForVoId(MusicPlayBank), out var list)) return;

        _musicBankCache.Clear();
        foreach (var soundBankChunk in list.OfType<SoundBankHierarchyChunk>())
        {
            foreach (var hircObjectBase in soundBankChunk.Objects)
            {
                _musicBankCache.Add(hircObjectBase.Id, hircObjectBase);
            }
        }
    }
    
    public async ValueTask InitializeAsync()
    {
        _languageToPck.Clear();
        
        await foreach (var vfsAudioPck in GetAudioPckContentAsync())
        {
            foreach (var contentLanguage in vfsAudioPck.Content.Languages)
            {
                logger.LogInformation("Indexing audio package [{block}]:[{lang}] {path}", vfsAudioPck.Block, contentLanguage.Name, vfsAudioPck.Path);
                AddToListDict(_languageToPck, contentLanguage.Name, vfsAudioPck);
            }
        }
        InitializeMusicBank();
    }
    
    private IAsyncEnumerable<VfsAudioPck> GetAudioPckContentAsync()
    {
        return vfs.BlockTypes.Intersect(KnownAudioBlocks).ToAsyncEnumerable()
            .SelectMany(blockType => vfs[blockType].ParseAudioPckFromBlockAsync()
                .Select(c => new VfsAudioPck(blockType, c.Item1, c.Item2)));
    }

    public bool HasAudioByVoiceId(string language, string voId)
    {
        var hash = ((int)PckMapper.ComputeFNV1HashForVoId(voId)).ToString();
        
        var table = tableManager.GetGenericTable("AudioDialog");
        if (!table.TryGetValue(hash, out var json)
            || !json.TryGetProperty("path", out var pathProperty)
            || pathProperty.GetString() is not { Length: > 0 } path) return false;
        
        if (_languageToPck.FirstOrDefault(k => k.Key == language) is not { Value.Count: > 0 } pair) return false;
        foreach (var vfsAudioPck in pair.Value)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path, voId))
            {
                if (!vfsAudioPck.Content.TryGetEntry(audioHash, out var pckEntry)) continue;
                return true;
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
            || !json.TryGetProperty("path", out var pathProperty)
            || pathProperty.GetString() is not { Length: > 0 } path) return false;

        return TryExtractAudioFile(language, path, null, out data);
    }

    private bool TryExtractHircEventFileCore(PckFileEntry pckEntry, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (!TryGetBankChunks(pckEntry.FileId, out var chunks)) return false;

        var hircChunk = chunks.OfType<SoundBankHierarchyChunk>().FirstOrDefault();
        if (hircChunk is null) return false;

        var hircObjects = hircChunk.Objects;
        // resolve route: event -> action -> container -> source -> media chunk

        if (hircObjects.OfType<Event>().FirstOrDefault(e => e.Id == pckEntry.FileId) is not {} root
            || hircObjects.OfType<EventAction>().FirstOrDefault(a => root.ActionIds.Contains(a.Id)) is not {} action
            || hircObjects.OfType<Container>().FirstOrDefault(c => action.ObjectId == c.Id) is not {} container
            || hircObjects.OfType<Sound>().FirstOrDefault(s => container.ChildIds.Contains(s.Id)) is not {} sound) return false;
        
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
        Span<byte> magic = new byte[4];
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

    public bool HasSpaceShipMusic(string itemId)
    {
        if (!tableManager.GenericFactory.TryGetGenericValue("SpaceshipMusicTable", out var table)
            || !table.TryGetValue(itemId, out var musicItem)
            || !musicItem.TryGetProperty("musicEvent", out var musicEventProperty)
            || musicEventProperty.GetString() is not { Length: > 0} musicEvent) return false;
        
        var stateHash = PckMapper.ComputeFNV1HashForVoId(musicEvent);

        if (!TryGetBankChunks(stateHash, out var eventChunks)
            || eventChunks.OfType<SoundBankHierarchyChunk>().FirstOrDefault() is not {} hircChunk
            || hircChunk.Objects.OfType<EventAction>().FirstOrDefault(e => e.StateId > 0) is not {} action) return false;

        var targetStateId = action.StateId;

        if (MusicSwitchContainer.Paths.Children
                .OfType<MusicPathEndpoint>()
                .FirstOrDefault(c => c.FromStateOrSwitchId == targetStateId) is not {} state
            || !_musicBankCache.TryGetValue(state.AudioId, out var rawMusicObject)
            || rawMusicObject is not MusicPlaylistContainer container
            || container.ChildIds.Length == 0
            || !_musicBankCache.TryGetValue(container.ChildIds[0], out var rawMusicSeg)
            || rawMusicSeg is not MusicSegment segment
            || segment.ChildIds.Length == 0
            || !_musicBankCache.TryGetValue(segment.ChildIds[0], out var rawTrack)
            || rawTrack is not MusicTrack track
            || track.Sounds.Length == 0) return false;

        return true;
    }
    
    public bool TryGetSpaceShipMusic(string itemId, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (!tableManager.GenericFactory.TryGetGenericValue("SpaceshipMusicTable", out var table)
            || !table.TryGetValue(itemId, out var musicItem)
            || !musicItem.TryGetProperty("musicEvent", out var musicEventProperty)
            || musicEventProperty.GetString() is not { Length: > 0} musicEvent) return false;
        
        var stateHash = PckMapper.ComputeFNV1HashForVoId(musicEvent);

        if (!TryGetBankChunks(stateHash, out var eventChunks)
            || eventChunks.OfType<SoundBankHierarchyChunk>().FirstOrDefault() is not {} hircChunk
            || hircChunk.Objects.OfType<EventAction>().FirstOrDefault(e => e.StateId > 0) is not {} action) return false;

        var targetStateId = action.StateId;

        if (MusicSwitchContainer.Paths.Children
                .OfType<MusicPathEndpoint>()
                .FirstOrDefault(c => c.FromStateOrSwitchId == targetStateId) is not {} state
            || !_musicBankCache.TryGetValue(state.AudioId, out var rawMusicObject)
            || rawMusicObject is not MusicPlaylistContainer container
            || container.ChildIds.Length == 0
            || !_musicBankCache.TryGetValue(container.ChildIds[0], out var rawMusicSeg)
            || rawMusicSeg is not MusicSegment segment
            || segment.ChildIds.Length == 0
            || !_musicBankCache.TryGetValue(segment.ChildIds[0], out var rawTrack)
            || rawTrack is not MusicTrack track
            || track.Sounds.Length == 0) return false;
        
        return TryGetWemTo(track.Sounds[0].AudioId, out data);
    }
    
    public bool TryExtractAudioFile(string language, string? path, string? voId, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (_languageToPck.FirstOrDefault(k => k.Key == language) is not { Value.Count: > 0 } pair) return false;
        foreach (var vfsAudioPck in pair.Value)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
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
        foreach (var vfsAudioPck in _languageToPck.Values.SelectMany(i => i))
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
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
        foreach (var vfsAudioPck in _languageToPck.Values.SelectMany(i => i))
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            var entryType = pckStream.PeekPckEntryType();

            if (!entryType.Equals(EntryType.Bank)) return false;
            var sb = new InMemorySoundBank(pckStream.ReadFullPckEntry((int)pckEntry.Size));
            
            chunks = [];
            foreach (var soundBankChunkType in Enum.GetValues<SoundBankChunkType>())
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
        
        foreach (var vfsAudioPck in _languageToPck.Values.SelectMany(i => i))
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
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
                                treeEventIds.AddRange(hierarchyEvent.ActionIds.Select(a => (ulong)a));
                                break;
                            case EventAction hierarchyEventAction:
                                if (hierarchyEventAction.ObjectId > 0) treeEventIds.Add(hierarchyEventAction.ObjectId);
                                if (hierarchyEventAction.StateId > 0) treeEventIds.Add(hierarchyEventAction.StateId);
                                if (hierarchyEventAction.GroupId > 0) treeEventIds.Add(hierarchyEventAction.GroupId);
                                break;
                            case MusicTrack track:
                                treeEventIds.AddRange((track.ChildIds ?? []).Select(a => (ulong)a));
                                treeEventIds.AddRange((track.Sounds ?? []).SelectMany(s => (s.ChildIds ?? []).Append(s.AudioId)).Select(a => (ulong)a));
                                break;
                            case MusicPlaylistContainer playlistContainer:
                                treeEventIds.AddRange(playlistContainer.Playlist.SegmentId);
                                break;
                            case MusicObject musicObject:
                                treeEventIds.AddRange(musicObject.ChildIds.Select(a => (ulong)a));
                                break;
                        }
                    }
                    foreach (var bankResult in treeEventIds.SelectMany(hircSubTrack => FindHash(hircSubTrack, history)))
                    {
                        yield return bankResult;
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
        
        foreach (var vfsAudioPck in _languageToPck.Values.SelectMany(i => i))
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            stream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);

            return true;
        }

        return false;
    }

    public IEnumerable<ulong> EnumerableBankIds(int page = 0, int pageSize = 1000)
    {
        return _languageToPck.Values.SelectMany(i => i.SelectMany(p => p.Content.Entries.Select(e => e.FileId)))
            .Skip(page * pageSize)
            .Take(Math.Min(1000, pageSize));
    }
}

public record VfsAudioPck(EVFSBlockType Block, string Path, PckContent Content);