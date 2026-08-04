using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BydTools.VFS;
using BydTools.VFS.Pck;
using BydTools.VFS.Wwise;
using FileFormat.WwiseBnk;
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
    }
    
    private IAsyncEnumerable<VfsAudioPck> GetAudioPckContentAsync()
    {
        return vfs.BlockTypes.Intersect(KnownAudioBlocks).ToAsyncEnumerable()
            .SelectMany(blockType => vfs[blockType].ParseAudioPckFromBlockAsync()
                .Select(c => new VfsAudioPck(blockType, c.Item1, c.Item2)));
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

    private bool TryExtractAudioFileCore(
        VfsBlock vfsBlock, 
        in FVFBlockFileInfo pck, 
        List<VfsAudioPck> manifests, 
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

        if (magic.SequenceEqual("BKHD"u8))
        {
            var reader = new WwiseBnkReader(pckStream);
            var hircIds = reader.HircObjects
                .Where(h => h.Type > 0 && !history.Contains(h.Id))
                .Select(h => (ulong)h.Id)
                .ToList();
            var files = _languageToPck.Values.SelectMany(i => i).SelectMany(e =>
            {
                return hircIds.Select(id =>
                {
                    var result = e.Content.TryGetEntry(id, out var entry)!;
                    return (result, entry);
                });
            }).Where(r => r.result).Select(r => r.entry);
            foreach (var hircSubTrack in files)
            {
                logger.LogWarning("sub hirc id: {}", hircSubTrack.FileId);
                if (TryExtractAudioFileCore(vfsBlock, in pck, manifests, manifest, hircSubTrack!, history, out data)) return true;
            }
            logger.LogWarning("wem count: {}", reader.Wems.Count);
            return false;
        }

        if (magic.SequenceEqual("RIFF"u8) || magic.SequenceEqual("RIFX"u8))
        {
            data = WemExtractor.DecodeToMp3(pckStream, "1.wem");
            return true;
        }

        logger.LogWarning("Not supported codec: {codec}", Encoding.ASCII.GetString(magic));
        return false;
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
                if (TryExtractAudioFileCore(vfsBlock, in vfsFileInfo, pair.Value, vfsAudioPck, pckEntry, [], out data)) return true;
            }
        }
        
        return false;
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum EntryType
    {
        Bank,
        Wem,
        Plug,
        Unknown,
    }
    public record BankResult(ulong Id, EVFSBlockType Block, string Path, EntryType Type, List<ulong> ChildIds);

    public IEnumerable<BankResult> FindHash(
        ulong hash,
        HashSet<ulong> history)
    {
        if (!history.Add(hash)) yield break;
        
        foreach (var vfsAudioPck in _languageToPck.Values.SelectMany(i => i))
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            if (!vfsAudioPck.Content.TryGetEntry(hash, out var pckEntry)) continue;

            using var pckStream = vfsBlock.OpenPckFileStream(in vfsFileInfo, pckEntry, vfsAudioPck.Content.Encrypted);
            Span<byte> magic = new byte[4];
            pckStream.ReadExactly(magic);
            pckStream.Seek(0, SeekOrigin.Begin);

            var entryType = Encoding.ASCII.GetString(magic) switch
            {
                "BKHD" => EntryType.Bank,
                "RIFF" or "RIFX" => EntryType.Wem,
                "PLUG" => EntryType.Plug,
                _ => EntryType.Unknown,
            };
            
        
            if (entryType == EntryType.Bank)
            {
                var data = new byte[pckEntry.Size];
                pckStream.ReadExactly(data);
                var sb = new InMemorySoundBank(data);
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
                                treeEventIds.Add(hierarchyEventAction.ObjectId);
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

}

public record VfsAudioPck(EVFSBlockType Block, string Path, PckContent Content);