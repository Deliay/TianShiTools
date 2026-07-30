using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using BydTools.VFS;
using BydTools.VFS.Pck;
using BydTools.VFS.Wwise;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.AssetBundle.Vfs.Pck;

namespace TianShiTools.Database.Api.Endfield;

public class AudioManager(VfsDirectory vfs, TableManager tableManager, ILogger<AudioManager> logger)
{
    private static readonly HashSet<EVFSBlockType> KnownAudioBlocks =
    [
        EVFSBlockType.AudioChinese, 
        EVFSBlockType.AudioEnglish, 
        EVFSBlockType.AudioJapanese, 
        EVFSBlockType.AudioKorean,
        EVFSBlockType.HotfixAudio,
        EVFSBlockType.Audio,
        EVFSBlockType.AuditAudio,
        EVFSBlockType.InitAudio,
    ];

    private static readonly HashSet<EVFSBlockType> KnownDialogBlocks =
    [
        EVFSBlockType.AudioChinese, 
        EVFSBlockType.AudioEnglish, 
        EVFSBlockType.AudioJapanese, 
        EVFSBlockType.AudioKorean,
        EVFSBlockType.HotfixAudio,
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
    
    public async ValueTask InitializeAsync()
    {
        var table = tableManager.GetGenericTable("AudioDialog");
        
        _audioFiles = table.Select(kv => kv.Value.GetProperty("path")!.GetString()!).ToHashSet();
        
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
    
    private static uint ComputeFNV1Hash(string input) 
    { 
        const uint prime = 0x01000193; 
        const uint offsetBasis = 0x811C9DC5; 
   
        uint hash = offsetBasis; 
   
        foreach (char c in input) 
        { 
            uint ch = c; 
            if (ch - 'A' <= 'Z' - 'A') 
                ch += 0x20u; 
            hash = (hash * prime) ^ ch; 
        } 
   
        return hash; 
    }

    public bool TryExtractAudioByVoiceId(string language, string voId, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        var hash = ((int)ComputeFNV1Hash(voId)).ToString();
        
        var table = tableManager.GetGenericTable("AudioDialog");
        if (!table.TryGetValue(hash, out var json)
            || !json.TryGetProperty("path", out var pathProperty)
            || pathProperty.GetString() is not { Length: > 0 } path) return false;

        return TryExtractAudioFile(language, path, out data);
    }

    public bool TryExtractAudioFile(string language, string path, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (_languageToPck.FirstOrDefault(k => k.Key == language) is not { Value.Count: > 0 } pair) return false;
        foreach (var vfsAudioPck in pair.Value)
        {
            if (!vfs.TryGetValue(vfsAudioPck.Block, out var vfsBlock)) continue;
            if (!vfs[vfsAudioPck.Block].TryGetFile(vfsAudioPck.Path, out var vfsFileInfo)) continue;
            foreach (var audioHash in PckMapper.GetAudioHashes(language, path))
            {
                if (!vfsAudioPck.Content.TryGetEntry(audioHash, out var pckFileInfo)) continue;

                using var underlyingStream = vfsBlock.OpenVfsExtractStream(vfsFileInfo);
                var size = (int)pckFileInfo.Size;
                underlyingStream.Seek(pckFileInfo.Offset, SeekOrigin.Begin);
                byte[] buffer = ArrayPool<byte>.Shared.Rent(size);
                try
                {
                    var span = buffer.AsSpan(0, size);
                    underlyingStream.ReadExactly(span);
                    PckParser.DecipherInplace(span, (uint)pckFileInfo.FileId, 0);

                    var magic = buffer[..4];
                    if (magic.SequenceEqual("BKHD"u8) || magic.SequenceEqual("PLUG"u8))
                    {
                        logger.LogWarning("Not supported codec: {codec}", Encoding.ASCII.GetString(magic));
                        return false;
                    }

                    if (magic.SequenceEqual("RIFF"u8) || magic.SequenceEqual("RIFX"u8))
                    {
                        data = WemExtractor.DecodeToMp3(span, path);
                        return true;
                    }

                    return false;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }
        }
        
        return false;
    }

}

public record VfsAudioPck(EVFSBlockType Block, string Path, PckContent Content);