using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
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
            foreach (var contentLanguage in vfsAudioPck.Content.Languages.Where(l => l.Name != "sfx"))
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

    public bool TryExtractAudioFile(string language, string path, [NotNullWhen(true)] out Stream? data)
    {
        data = null;
        if (_languageToPck.FirstOrDefault(k => k.Value.Count > 1 && k.Key == language) is not { Value.Count: > 0 } pair) return false;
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
                        return false;
                    }

                    if (magic.SequenceEqual("RIFF"u8) || magic.SequenceEqual("RIFX"u8))
                    {
                        var fileName = Path.GetFileNameWithoutExtension(path) + ".mp3";
                        var codec = WemFormatReader.DetectCodec(span);
                        var wemInfo = WemFormatReader.Parse(span);
                        data = WemExtractor.DecodeToMp3(span, fileName);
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