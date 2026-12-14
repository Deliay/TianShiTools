using System.Collections.Frozen;
using System.Text.Json;
using BydTools.VFS;
using BydTools.VFS.Pck;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.AssetBundle.Vfs.Pck;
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
            hashDict.ToFrozenDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
    }

    public void Reset()
    {
        Volatile.Write(ref _state, AudioIndexState.Empty);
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
}
