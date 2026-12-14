using System.Collections.Frozen;
using System.Text.Json;
using BydTools.VFS.Pck;
using WwiseParserLib.Structures.Chunks;
using WwiseParserLib.Structures.Objects.HIRC;

namespace TianShiTools.Database.Common.Endfield.Audio;

/// <summary>
/// Shared, data-driven resolver for Arknights: Endfield spaceship music and map/area BGM.
/// Works identically for both Database.Api and Database.Direct.Api via pluggable table &amp; bank delegates.
/// </summary>
public static class MapBgmResolver
{
    public static uint Hash(string name) => PckMapper.ComputeFNV1HashForVoId(name);

    public const string MasterMusicBankName = "au_music_main";
    public static readonly ulong MasterMusicBankId = Hash(MasterMusicBankName);

    public const string SpaceshipMusicPlayBankName = "au_music_dijiang_player_play";
    public static readonly ulong SpaceshipMusicPlayBankId = Hash(SpaceshipMusicPlayBankName);

    /// <summary>
    /// AudioCueTable key for level initialization music cue.
    /// </summary>
    public const string LevelInitAudioCueKey = "-1926946121";

    // Well-known Wwise StateGroup IDs in Master Music Bank (au_music_main)
    public static readonly uint MusicStateGroupId = Hash("music_state");
    public static readonly uint MusicSwitchTypeGroupId = Hash("music_switch_type");
    public static readonly uint MusicMapGroupId = Hash("music_map");
    public static readonly uint MusicLevelGroupId = Hash("music_map_lv");

    // Well-known music_switch_type State IDs
    public static readonly uint SwitchTypeStateBasedId = Hash("state_based");
    public static readonly uint SwitchTypeMapBasedId = Hash("map_based");

    // Well-known spaceship default BGM states in au_music_main (base01_lv001 / O.M.V. Dijiang lobby)
    private static readonly uint StateExploringId = Hash("exploring");
    private static readonly uint StateTundraId = Hash("tundra");
    private static readonly uint StateLv000Id = Hash("lv_000");
    private static readonly uint StateSpaceshipId = Hash("spaceship");
    private static readonly uint StateLobbyId = Hash("lobby");
    private static readonly uint StateDijiangDefaultId = Hash("dijiang_default");

    // Well-known music_map State IDs
    private static readonly FrozenDictionary<uint, string> KnownMusicMapNames = new Dictionary<uint, string>
    {
        [Hash("tundra")] = "tundra",
        [Hash("hongshan")] = "hongshan",
        [Hash("dungeon")] = "dungeon",
    }.ToFrozenDictionary();

    // Standard music_state modes to evaluate for each map
    private static readonly (string Name, uint StateId)[] StandardMusicModes =
    [
        ("exploring", Hash("exploring")),
        ("combat", Hash("combat_general")),
        ("boss", Hash("combat_boss")),
        ("factory", Hash("factory")),
        ("dialogue", Hash("dialogue")),
    ];

    public readonly struct TableView
    {
        private readonly JsonElement _json;
        private readonly bool _hasJson;
        private readonly IReadOnlyDictionary<string, JsonElement>? _dict;

        public TableView(JsonElement json)
        {
            _json = json;
            _hasJson = json.ValueKind == JsonValueKind.Object;
            _dict = null;
        }

        public TableView(IReadOnlyDictionary<string, JsonElement>? dict)
        {
            _json = default;
            _hasJson = false;
            _dict = dict;
        }

        public bool IsValid => _hasJson || _dict is not null;

        public bool TryGetValue(string key, out JsonElement value)
        {
            if (_dict is not null)
                return _dict.TryGetValue(key, out value);
            if (_hasJson)
                return _json.TryGetProperty(key, out value);
            value = default;
            return false;
        }

        public IEnumerable<KeyValuePair<string, JsonElement>> EnumerateEntries()
        {
            if (_dict is not null)
            {
                foreach (var kv in _dict) yield return kv;
                yield break;
            }
            if (_hasJson)
            {
                foreach (var prop in _json.EnumerateObject())
                    yield return new KeyValuePair<string, JsonElement>(prop.Name, prop.Value);
            }
        }

        public static implicit operator TableView(JsonElement? json)
            => json is { ValueKind: JsonValueKind.Object } el ? new TableView(el) : default;
    }

    public sealed class MasterMusicBankIndex
    {
        public required FrozenDictionary<uint, MusicSwitchContainer> SwitchContainers { get; init; }
        public required FrozenDictionary<uint, MusicPlaylistContainer> Playlists { get; init; }
        public required FrozenDictionary<uint, MusicSegment> Segments { get; init; }
        public required FrozenDictionary<uint, MusicTrack> Tracks { get; init; }
        public required MusicSwitchContainer? RootSwitchContainer { get; init; }
    }

    public sealed class SpaceshipMusicBankIndex
    {
        public required FrozenDictionary<uint, HIRCObjectBase> Objects { get; init; }
        public required MusicSwitchContainer? SwitchContainer { get; init; }
    }

    public static MasterMusicBankIndex? BuildMasterBankIndex(List<SoundBankChunk>? chunks)
    {
        if (chunks is null) return null;

        var switchContainers = new Dictionary<uint, MusicSwitchContainer>();
        var playlists = new Dictionary<uint, MusicPlaylistContainer>();
        var segments = new Dictionary<uint, MusicSegment>();
        var tracks = new Dictionary<uint, MusicTrack>();
        var events = new Dictionary<uint, Event>();
        var actions = new Dictionary<uint, EventAction>();

        foreach (var chunk in chunks)
        {
            if (chunk is not SoundBankHierarchyChunk hirc) continue;
            foreach (var obj in hirc.Objects)
            {
                switch (obj)
                {
                    case MusicSwitchContainer msc:
                        switchContainers[msc.Id] = msc;
                        break;
                    case MusicPlaylistContainer mpc:
                        playlists[mpc.Id] = mpc;
                        break;
                    case MusicSegment seg:
                        segments[seg.Id] = seg;
                        break;
                    case MusicTrack trk:
                        tracks[trk.Id] = trk;
                        break;
                    case Event ev:
                        events[ev.Id] = ev;
                        break;
                    case EventAction act:
                        actions[act.Id] = act;
                        break;
                }
            }
        }

        if (switchContainers.Count == 0) return null;

        // Discover root MusicSwitchContainer dynamically from Event(au_music_main) -> EventAction.ObjectId
        MusicSwitchContainer? rootMsc = null;
        if (events.TryGetValue((uint)MasterMusicBankId, out var mainEvent) && mainEvent.ActionIds is not null)
        {
            foreach (var actionId in mainEvent.ActionIds)
            {
                if (actions.TryGetValue(actionId, out var action)
                    && switchContainers.TryGetValue(action.ObjectId, out var candidate))
                {
                    rootMsc = candidate;
                    break;
                }
            }
        }

        // Fallback: match the container keyed by [music_state, music_switch_type, music_map, music_map_lv]
        rootMsc ??= switchContainers.Values.FirstOrDefault(msc =>
            msc.GroupIds is { Length: >= 4 } g
            && g.Contains(MusicStateGroupId)
            && g.Contains(MusicSwitchTypeGroupId)
            && g.Contains(MusicMapGroupId)
            && g.Contains(MusicLevelGroupId));

        return new MasterMusicBankIndex
        {
            SwitchContainers = switchContainers.ToFrozenDictionary(),
            Playlists = playlists.ToFrozenDictionary(),
            Segments = segments.ToFrozenDictionary(),
            Tracks = tracks.ToFrozenDictionary(),
            RootSwitchContainer = rootMsc,
        };
    }

    public static SpaceshipMusicBankIndex? BuildSpaceshipBankIndex(List<SoundBankChunk>? chunks)
    {
        if (chunks is null) return null;

        var objects = new Dictionary<uint, HIRCObjectBase>();
        MusicSwitchContainer? switchContainer = null;

        foreach (var chunk in chunks)
        {
            if (chunk is not SoundBankHierarchyChunk hirc) continue;
            foreach (var obj in hirc.Objects)
            {
                objects[obj.Id] = obj;
                if (switchContainer is null && obj is MusicSwitchContainer msc)
                {
                    switchContainer = msc;
                }
            }
        }

        return new SpaceshipMusicBankIndex
        {
            Objects = objects.ToFrozenDictionary(),
            SwitchContainer = switchContainer,
        };
    }

    public static async ValueTask<ulong?> ResolveSpaceshipMusicWemIdAsync(
        SpaceshipMusicBankIndex? spaceshipBank,
        MasterMusicBankIndex? masterBank,
        string musicEvent,
        Func<ulong, CancellationToken, ValueTask<List<SoundBankChunk>?>> getBankChunksAsync,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(musicEvent))
            return null;

        var eventHash = Hash(musicEvent);
        var eventChunks = await getBankChunksAsync(eventHash, cancellationToken).ConfigureAwait(false);
        uint targetStateId = 0;
        if (eventChunks is not null)
        {
            foreach (var chunk in eventChunks)
            {
                if (chunk is not SoundBankHierarchyChunk hirc) continue;
                foreach (var obj in hirc.Objects)
                {
                    if (obj is EventAction action && action.StateId > 0)
                    {
                        targetStateId = action.StateId;
                        break;
                    }
                }
                if (targetStateId > 0) break;
            }
        }

        // 1. Primary lookup in au_music_dijiang_player_play (default_banks.pck)
        if (spaceshipBank?.SwitchContainer is not null && targetStateId > 0)
        {
            MusicPathEndpoint? endpoint = null;
            if (spaceshipBank.SwitchContainer.Paths?.Children is not null)
            {
                foreach (var child in spaceshipBank.SwitchContainer.Paths.Children)
                {
                    if (child is MusicPathEndpoint ep && ep.FromStateOrSwitchId == targetStateId)
                    {
                        endpoint = ep;
                        break;
                    }
                }
            }

            if (endpoint is not null
                && spaceshipBank.Objects.TryGetValue(endpoint.AudioId, out var rawObj)
                && rawObj is MusicPlaylistContainer container
                && container.ChildIds is { Length: > 0 }
                && spaceshipBank.Objects.TryGetValue(container.ChildIds[0], out var rawSeg)
                && rawSeg is MusicSegment segment
                && segment.ChildIds is { Length: > 0 }
                && spaceshipBank.Objects.TryGetValue(segment.ChildIds[0], out var rawTrack)
                && rawTrack is MusicTrack track
                && track.Sounds is { Length: > 0 })
            {
                return track.Sounds[0].AudioId;
            }
        }

        // 2. Fallback for dijiang_default (item_music_fac_dijiang):
        //    In au_music_dijiang_player_play, dijiang_default points to a silent segment so the spaceship's
        //    default BGM plays from au_music_main (tundra -> lv_000 -> spaceship -> lobby, WEM in default_stream).
        if (masterBank is not null
            && (targetStateId == StateDijiangDefaultId
                || musicEvent.EndsWith("dijiang_default", StringComparison.OrdinalIgnoreCase)))
        {
            return ResolveDijiangDefaultWemId(masterBank);
        }

        return null;
    }

    private static ulong? ResolveDijiangDefaultWemId(MasterMusicBankIndex masterBank)
    {
        var states = new Dictionary<uint, uint>
        {
            [MusicStateGroupId] = StateExploringId,
            [MusicSwitchTypeGroupId] = SwitchTypeStateBasedId,
            [MusicMapGroupId] = StateTundraId,
            [MusicLevelGroupId] = StateLv000Id,
        };

        var lv000Mode = EvaluateMode(masterBank, "exploring", StateExploringId, states);
        if (lv000Mode?.SwitchContainerId is not { } lv000MscId
            || !masterBank.SwitchContainers.TryGetValue(lv000MscId, out var lv000Msc))
        {
            return null;
        }

        // Step into "spaceship" branch -> "lobby" branch
        var spaceshipObjId = FindDirectChildAudioId(lv000Msc, StateSpaceshipId);
        if (spaceshipObjId is null) return null;

        if (masterBank.SwitchContainers.TryGetValue(spaceshipObjId.Value, out var spaceshipMsc))
        {
            var lobbyObjId = FindDirectChildAudioId(spaceshipMsc, StateLobbyId);
            if (lobbyObjId is not null)
            {
                var lobbyWems = ResolveWemsFromObject(masterBank, lobbyObjId.Value, []);
                if (lobbyWems.Length > 0) return lobbyWems[0];
            }
        }

        var fallbackWems = ResolveWemsFromObject(masterBank, spaceshipObjId.Value, []);
        return fallbackWems.Length > 0 ? fallbackWems[0] : null;
    }

    private static uint? FindDirectChildAudioId(MusicSwitchContainer msc, uint stateId)
    {
        if (msc.Paths?.Children is null) return null;
        foreach (var child in msc.Paths.Children)
        {
            if (child is MusicPathEndpoint ep && ep.FromStateOrSwitchId == stateId)
                return ep.AudioId;
        }
        return null;
    }

    public static string? InferLevelIdFromSpaceshipEvent(string? musicEvent)
    {
        if (string.IsNullOrEmpty(musicEvent)) return null;
        const string prefix = "au_music_dijiang_player_";
        if (!musicEvent.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var core = musicEvent[prefix.Length..];
        if (core.Equals("dijiang_default", StringComparison.OrdinalIgnoreCase))
            return "base01_lv001";

        if (core.EndsWith("_theme", StringComparison.OrdinalIgnoreCase))
            return core[..^"_theme".Length];

        return core;
    }

    public static async ValueTask<List<SpaceshipMusicInfo>> GetSpaceshipMusicListAsync(
        SpaceshipMusicBankIndex? spaceshipBank,
        MasterMusicBankIndex? masterBank,
        TableView spaceshipMusicTable,
        TableView itemTable,
        Func<string, string?> resolveI18n,
        Func<ulong, CancellationToken, ValueTask<List<SoundBankChunk>?>> getBankChunksAsync,
        CancellationToken cancellationToken = default)
    {
        var results = new List<SpaceshipMusicInfo>();
        if (!spaceshipMusicTable.IsValid)
            return results;

        foreach (var (itemId, entry) in spaceshipMusicTable.EnumerateEntries())
        {
            if (entry.ValueKind != JsonValueKind.Object) continue;

            var albumId = GetString(entry, "albumId") ?? "";
            var order = GetInt(entry, "order");
            var duration = GetInt(entry, "duration");
            var musicEvent = GetString(entry, "musicEvent") ?? "";
            var musicEventSample = GetString(entry, "musicEventSample");
            var levelId = InferLevelIdFromSpaceshipEvent(musicEvent);

            string? nameId = null;
            string? name = null;
            string? decoDescId = null;
            string? decoDesc = null;

            if (itemTable.TryGetValue(itemId, out var itemEntry)
                && itemEntry.ValueKind == JsonValueKind.Object)
            {
                nameId = GetI18nId(itemEntry, "name");
                if (nameId is not null) name = resolveI18n(nameId);

                decoDescId = GetI18nId(itemEntry, "decoDesc");
                if (decoDescId is not null) decoDesc = resolveI18n(decoDescId);
            }

            var wemId = await ResolveSpaceshipMusicWemIdAsync(
                spaceshipBank, masterBank, musicEvent, getBankChunksAsync, cancellationToken).ConfigureAwait(false);

            results.Add(new SpaceshipMusicInfo(
                ItemId: itemId,
                AlbumId: albumId,
                Order: order,
                Duration: duration,
                MusicEvent: musicEvent,
                MusicEventSample: string.IsNullOrEmpty(musicEventSample) ? null : musicEventSample,
                LevelId: levelId,
                NameId: nameId,
                Name: name,
                DecoDescId: decoDescId,
                DecoDesc: decoDesc,
                WemId: wemId));
        }

        results.Sort(static (a, b) =>
        {
            var cmp = string.Compare(a.AlbumId, b.AlbumId, StringComparison.Ordinal);
            return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
        });

        return results;
    }

    public static async ValueTask<List<MapBgmSummary>> GetAllMapBgmSummariesAsync(
        MasterMusicBankIndex? masterBank,
        SpaceshipMusicBankIndex? spaceshipBank,
        TableView audioLevelTable,
        TableView audioCueTable,
        TableView levelDescTable,
        TableView spaceshipMusicTable,
        TableView itemTable,
        Func<string, string?> resolveI18n,
        Func<ulong, CancellationToken, ValueTask<List<SoundBankChunk>?>> getBankChunksAsync,
        CancellationToken cancellationToken = default)
    {
        var spaceshipList = await GetSpaceshipMusicListAsync(
            spaceshipBank, masterBank, spaceshipMusicTable, itemTable, resolveI18n, getBankChunksAsync, cancellationToken)
            .ConfigureAwait(false);

        var spaceshipByLevel = new Dictionary<string, MapBgmSpaceshipRef>(StringComparer.Ordinal);
        foreach (var item in spaceshipList)
        {
            if (item.LevelId is { Length: > 0 } lv)
            {
                spaceshipByLevel.TryAdd(lv, new MapBgmSpaceshipRef(
                    item.ItemId, item.Name, item.DecoDesc, item.Duration, item.WemId));
            }
        }

        var levelIds = CollectAllKnownLevelIds(audioLevelTable, audioCueTable, spaceshipByLevel.Keys);
        var eventStateCache = new Dictionary<ulong, List<(uint GroupId, uint StateId)>>();

        var summaries = new List<MapBgmSummary>(levelIds.Count);
        foreach (var levelId in levelIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var detail = await ResolveMapBgmDetailCoreAsync(
                levelId,
                masterBank,
                audioLevelTable,
                audioCueTable,
                levelDescTable,
                spaceshipByLevel.GetValueOrDefault(levelId),
                resolveI18n,
                getBankChunksAsync,
                eventStateCache,
                cancellationToken).ConfigureAwait(false);

            if (detail is null) continue;

            summaries.Add(new MapBgmSummary(
                LevelId: detail.LevelId,
                LevelNameId: detail.LevelNameId,
                LevelName: detail.LevelName,
                SwitchType: detail.SwitchType,
                MusicMap: detail.MusicMap,
                InitEvents: detail.InitEvents,
                SpaceshipMusic: detail.SpaceshipMusic,
                WemCount: detail.AllWemIds.Length));
        }

        return summaries;
    }

    public static async ValueTask<MapBgmDetail?> GetMapBgmDetailAsync(
        string levelId,
        MasterMusicBankIndex? masterBank,
        SpaceshipMusicBankIndex? spaceshipBank,
        TableView audioLevelTable,
        TableView audioCueTable,
        TableView levelDescTable,
        TableView spaceshipMusicTable,
        TableView itemTable,
        Func<string, string?> resolveI18n,
        Func<ulong, CancellationToken, ValueTask<List<SoundBankChunk>?>> getBankChunksAsync,
        CancellationToken cancellationToken = default)
    {
        MapBgmSpaceshipRef? spaceshipRef = null;
        if (spaceshipMusicTable.IsValid)
        {
            var spaceshipList = await GetSpaceshipMusicListAsync(
                spaceshipBank, masterBank, spaceshipMusicTable, itemTable, resolveI18n, getBankChunksAsync, cancellationToken)
                .ConfigureAwait(false);
            var matched = spaceshipList.FirstOrDefault(x =>
                string.Equals(x.LevelId, levelId, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                spaceshipRef = new MapBgmSpaceshipRef(
                    matched.ItemId, matched.Name, matched.DecoDesc, matched.Duration, matched.WemId);
            }
        }

        return await ResolveMapBgmDetailCoreAsync(
            levelId,
            masterBank,
            audioLevelTable,
            audioCueTable,
            levelDescTable,
            spaceshipRef,
            resolveI18n,
            getBankChunksAsync,
            new Dictionary<ulong, List<(uint GroupId, uint StateId)>>(),
            cancellationToken).ConfigureAwait(false);
    }

    private static List<string> CollectAllKnownLevelIds(
        TableView audioLevelTable,
        TableView audioCueTable,
        IEnumerable<string> spaceshipLevelIds)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (key, _) in audioLevelTable.EnumerateEntries())
            set.Add(key);

        if (TryGetLevelHandlerMap(audioCueTable, out var lhm))
        {
            foreach (var prop in lhm.EnumerateObject())
                set.Add(prop.Name);
        }

        foreach (var lv in spaceshipLevelIds)
            set.Add(lv);

        var list = set.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    private static async ValueTask<MapBgmDetail?> ResolveMapBgmDetailCoreAsync(
        string levelId,
        MasterMusicBankIndex? masterBank,
        TableView audioLevelTable,
        TableView audioCueTable,
        TableView levelDescTable,
        MapBgmSpaceshipRef? spaceshipRef,
        Func<string, string?> resolveI18n,
        Func<ulong, CancellationToken, ValueTask<List<SoundBankChunk>?>> getBankChunksAsync,
        Dictionary<ulong, List<(uint GroupId, uint StateId)>> eventStateCache,
        CancellationToken cancellationToken)
    {
        JsonElement audioLevelEntry = default;
        var hasAudioLevel = audioLevelTable.TryGetValue(levelId, out audioLevelEntry)
            && audioLevelEntry.ValueKind == JsonValueKind.Object;

        JsonElement cueLevelEntry = default;
        var hasCueEntry = TryGetLevelHandlerMap(audioCueTable, out var lhm)
            && lhm.TryGetProperty(levelId, out cueLevelEntry)
            && cueLevelEntry.ValueKind == JsonValueKind.Object;

        if (!hasAudioLevel && !hasCueEntry && spaceshipRef is null)
            return null;

        // 1. Collect init event names from AudioCueTable and hashes from AudioLevel
        var initEventNames = new List<string>();
        var initEventHashes = new List<uint>();
        var seenHashes = new HashSet<uint>();

        if (hasCueEntry)
        {
            CollectStringsFromExpr(cueLevelEntry, initEventNames);
            foreach (var name in initEventNames)
            {
                var h = Hash(name);
                if (seenHashes.Add(h)) initEventHashes.Add(h);
            }
        }

        uint? battleMusicTriggerEvent = null;
        uint? customMusicModeBaseState = null;

        if (hasAudioLevel)
        {
            if (audioLevelEntry.TryGetProperty("levelInitEvent"u8, out var initArr)
                && initArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var elem in initArr.EnumerateArray())
                {
                    if (elem.TryGetInt64(out var signedVal) && signedVal != 0)
                    {
                        var h = unchecked((uint)(int)signedVal);
                        if (seenHashes.Add(h)) initEventHashes.Add(h);
                    }
                }
            }

            if (audioLevelEntry.TryGetProperty("battleMusicTriggerEvent"u8, out var btElem)
                && btElem.TryGetInt64(out var btVal) && btVal != 0)
            {
                battleMusicTriggerEvent = unchecked((uint)(int)btVal);
            }

            if (audioLevelEntry.TryGetProperty("customMusicModeBaseState"u8, out var cmElem)
                && cmElem.TryGetInt64(out var cmVal) && cmVal != 0)
            {
                customMusicModeBaseState = unchecked((uint)(int)cmVal);
            }
        }

        // 2. Resolve SetState actions from each init event's Wwise Event Bank
        var levelStates = new Dictionary<uint, uint>();
        foreach (var eventHash in initEventHashes)
        {
            if (!eventStateCache.TryGetValue(eventHash, out var stateList))
            {
                stateList = await ExtractSetStatesFromEventBankAsync(eventHash, getBankChunksAsync, cancellationToken)
                    .ConfigureAwait(false);
                eventStateCache[eventHash] = stateList;
            }

            foreach (var (groupId, stateId) in stateList)
            {
                levelStates[groupId] = stateId;
            }
        }

        // 3. Resolve level localized name from LevelDescTable
        string? levelNameId = null;
        string? levelName = null;
        if (levelDescTable.TryGetValue(levelId, out var descEntry)
            && descEntry.ValueKind == JsonValueKind.Object)
        {
            levelNameId = GetI18nId(descEntry, "showName");
            if (levelNameId is not null) levelName = resolveI18n(levelNameId);
        }

        string? switchType = null;
        if (levelStates.TryGetValue(MusicSwitchTypeGroupId, out var swId))
        {
            switchType = swId == SwitchTypeStateBasedId
                ? "state_based"
                : swId == SwitchTypeMapBasedId
                    ? "map_based"
                    : swId.ToString();
        }

        string? musicMap = null;
        if (levelStates.TryGetValue(MusicMapGroupId, out var mapId))
        {
            musicMap = KnownMusicMapNames.GetValueOrDefault(mapId, mapId.ToString());
        }

        // 4. Evaluate Master Music Bank decision tree for each music_state mode
        var modes = new List<MapBgmModeEntry>();
        var allWems = new HashSet<uint>();

        if (masterBank?.RootSwitchContainer is not null && levelStates.Count > 0)
        {
            var evalModes = new List<(string Name, uint StateId)>(StandardMusicModes);
            if (customMusicModeBaseState is { } customId
                && evalModes.All(m => m.StateId != customId))
            {
                evalModes.Add(("custom", customId));
            }

            foreach (var (modeName, modeStateId) in evalModes)
            {
                var statesForMode = new Dictionary<uint, uint>(levelStates)
                {
                    [MusicStateGroupId] = modeStateId,
                };

                var modeEntry = EvaluateMode(masterBank, modeName, modeStateId, statesForMode);
                if (modeEntry is null || modeEntry.AllWemIds.Length == 0) continue;

                modes.Add(modeEntry);
                foreach (var w in modeEntry.AllWemIds) allWems.Add(w);
            }
        }

        var sortedAllWems = allWems.ToArray();
        Array.Sort(sortedAllWems);

        return new MapBgmDetail(
            LevelId: levelId,
            LevelNameId: levelNameId,
            LevelName: levelName,
            SwitchType: switchType,
            MusicMap: musicMap,
            LevelStates: levelStates,
            InitEvents: initEventNames.Distinct(StringComparer.Ordinal).ToArray(),
            InitEventHashes: initEventHashes.ToArray(),
            BattleMusicTriggerEvent: battleMusicTriggerEvent,
            CustomMusicModeBaseState: customMusicModeBaseState,
            SpaceshipMusic: spaceshipRef,
            Modes: modes,
            AllWemIds: sortedAllWems);
    }

    private static async ValueTask<List<(uint GroupId, uint StateId)>> ExtractSetStatesFromEventBankAsync(
        ulong eventHash,
        Func<ulong, CancellationToken, ValueTask<List<SoundBankChunk>?>> getBankChunksAsync,
        CancellationToken cancellationToken)
    {
        var result = new List<(uint GroupId, uint StateId)>();
        var chunks = await getBankChunksAsync(eventHash, cancellationToken).ConfigureAwait(false);
        if (chunks is null) return result;

        foreach (var chunk in chunks)
        {
            if (chunk is not SoundBankHierarchyChunk hirc) continue;
            foreach (var obj in hirc.Objects)
            {
                if (obj is EventAction action && action.GroupId > 0 && action.StateId > 0)
                {
                    result.Add((action.GroupId, action.StateId));
                }
            }
        }

        return result;
    }

    private static MapBgmModeEntry? EvaluateMode(
        MasterMusicBankIndex bank,
        string modeName,
        uint modeStateId,
        IReadOnlyDictionary<uint, uint> states)
    {
        var currentMsc = bank.RootSwitchContainer;
        if (currentMsc is null) return null;

        var visitedMsc = new HashSet<uint>();

        while (currentMsc is not null && visitedMsc.Add(currentMsc.Id))
        {
            var groupIds = currentMsc.GroupIds ?? [];
            if (groupIds.Length == 0 || currentMsc.Paths is null)
                break;

            // Only step through this MSC if at least one of its groups is constrained by our level states
            bool anyGroupKnown = false;
            for (int i = 0; i < groupIds.Length; i++)
            {
                if (states.ContainsKey(groupIds[i]))
                {
                    anyGroupKnown = true;
                    break;
                }
            }

            if (!anyGroupKnown)
            {
                // Reached the sub-area / layer MSC for this map + mode
                var branches = FlattenSwitchContainer(bank, currentMsc);
                var modeWems = CollectDistinctWems(branches);
                return new MapBgmModeEntry(
                    Mode: modeName,
                    ModeStateId: modeStateId,
                    SwitchContainerId: currentMsc.Id,
                    SubGroupIds: groupIds,
                    Branches: branches,
                    AllWemIds: modeWems);
            }

            var matchedAudioId = MatchDecisionTree(currentMsc.Paths, groupIds, 0, states);
            if (matchedAudioId is null)
                return null;

            if (bank.SwitchContainers.TryGetValue(matchedAudioId.Value, out var nextMsc))
            {
                currentMsc = nextMsc;
            }
            else
            {
                var wems = ResolveWemsFromObject(bank, matchedAudioId.Value, []);
                if (wems.Length == 0) return null;

                var branch = new MapBgmBranch([], matchedAudioId.Value, wems);
                return new MapBgmModeEntry(
                    Mode: modeName,
                    ModeStateId: modeStateId,
                    SwitchContainerId: null,
                    SubGroupIds: [],
                    Branches: [branch],
                    AllWemIds: wems);
            }
        }

        return null;
    }

    private static uint? MatchDecisionTree(
        AudioPathNode node,
        uint[] groupIds,
        int depth,
        IReadOnlyDictionary<uint, uint> states)
    {
        if (node.Children is null || depth >= groupIds.Length)
            return null;

        var groupId = groupIds[depth];
        var hasState = states.TryGetValue(groupId, out var targetState);

        if (hasState)
        {
            foreach (var child in node.Children)
            {
                if (child.FromStateOrSwitchId != targetState) continue;
                var matched = MatchChild(child, groupIds, depth, states);
                if (matched is not null) return matched;
            }
        }

        foreach (var child in node.Children)
        {
            if (child.FromStateOrSwitchId != 0) continue;
            var matched = MatchChild(child, groupIds, depth, states);
            if (matched is not null) return matched;
        }

        return null;
    }

    private static uint? MatchChild(
        AudioPathElement child,
        uint[] groupIds,
        int depth,
        IReadOnlyDictionary<uint, uint> states)
    {
        if (child is MusicPathEndpoint ep)
            return ep.AudioId;

        if (child is AudioPathNode childNode)
            return MatchDecisionTree(childNode, groupIds, depth + 1, states);

        return null;
    }

    private static List<MapBgmBranch> FlattenSwitchContainer(MasterMusicBankIndex bank, MusicSwitchContainer msc)
    {
        var branches = new List<MapBgmBranch>();
        if (msc.Paths?.Children is null) return branches;

        void Walk(AudioPathElement elem, List<uint> prefix)
        {
            if (elem is AudioPathNode node)
            {
                prefix.Add(node.FromStateOrSwitchId);
                if (node.Children is not null)
                {
                    foreach (var c in node.Children)
                        Walk(c, prefix);
                }
                prefix.RemoveAt(prefix.Count - 1);
            }
            else if (elem is MusicPathEndpoint ep)
            {
                var path = new uint[prefix.Count + 1];
                prefix.CopyTo(path, 0);
                path[^1] = ep.FromStateOrSwitchId;

                var wems = ResolveWemsFromObject(bank, ep.AudioId, []);
                if (wems.Length > 0)
                {
                    branches.Add(new MapBgmBranch(path, ep.AudioId, wems));
                }
            }
        }

        var prefixBuf = new List<uint>();
        foreach (var child in msc.Paths.Children)
            Walk(child, prefixBuf);

        return branches;
    }

    private static uint[] ResolveWemsFromObject(MasterMusicBankIndex bank, uint objId, HashSet<uint> seen)
    {
        var wems = new HashSet<uint>();
        ResolveWemsCore(bank, objId, seen, wems);
        var arr = wems.ToArray();
        Array.Sort(arr);
        return arr;
    }

    private static void ResolveWemsCore(MasterMusicBankIndex bank, uint objId, HashSet<uint> seen, HashSet<uint> wems)
    {
        if (!seen.Add(objId)) return;

        if (bank.Tracks.TryGetValue(objId, out var track))
        {
            if (track.Sounds is not null)
            {
                foreach (var s in track.Sounds)
                {
                    if (s.AudioId > 0) wems.Add(s.AudioId);
                }
            }
            return;
        }

        if (bank.Segments.TryGetValue(objId, out var seg))
        {
            if (seg.ChildIds is not null)
            {
                foreach (var cid in seg.ChildIds)
                    ResolveWemsCore(bank, cid, seen, wems);
            }
            return;
        }

        if (bank.Playlists.TryGetValue(objId, out var playlist))
        {
            if (playlist.ChildIds is not null)
            {
                foreach (var cid in playlist.ChildIds)
                    ResolveWemsCore(bank, cid, seen, wems);
            }
            return;
        }

        if (bank.SwitchContainers.TryGetValue(objId, out var nestedMsc))
        {
            if (nestedMsc.ChildIds is not null)
            {
                foreach (var cid in nestedMsc.ChildIds)
                    ResolveWemsCore(bank, cid, seen, wems);
            }
        }
    }

    private static uint[] CollectDistinctWems(List<MapBgmBranch> branches)
    {
        var set = new HashSet<uint>();
        foreach (var b in branches)
        {
            foreach (var w in b.WemIds) set.Add(w);
        }
        var arr = set.ToArray();
        Array.Sort(arr);
        return arr;
    }

    private static bool TryGetLevelHandlerMap(TableView audioCueTable, out JsonElement levelHandlerMap)
    {
        if (audioCueTable.TryGetValue(LevelInitAudioCueKey, out var initCue)
            && initCue.ValueKind == JsonValueKind.Object
            && initCue.TryGetProperty("levelHandlerMap"u8, out levelHandlerMap)
            && levelHandlerMap.ValueKind == JsonValueKind.Object)
        {
            return true;
        }

        levelHandlerMap = default;
        return false;
    }

    private static void CollectStringsFromExpr(JsonElement element, List<string> output)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("exprType"u8, out var exprTypeProp)
                    && exprTypeProp.TryGetInt32(out var exprType)
                    && exprType == 3
                    && element.TryGetProperty("stringValue"u8, out var strProp)
                    && strProp.GetString() is { Length: > 0 } strVal)
                {
                    output.Add(strVal);
                }

                foreach (var prop in element.EnumerateObject())
                {
                    if (prop.NameEquals("conditionExpr"u8)) continue;
                    CollectStringsFromExpr(prop.Value, output);
                }
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    CollectStringsFromExpr(item, output);
                break;
        }
    }

    private static string? GetString(JsonElement obj, string propertyName)
        => obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static int GetInt(JsonElement obj, string propertyName)
        => obj.TryGetProperty(propertyName, out var prop) && prop.TryGetInt32(out var val)
            ? val
            : 0;

    private static string? GetI18nId(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out var prop) || prop.ValueKind != JsonValueKind.Object)
            return null;
        if (!prop.TryGetProperty("id"u8, out var idProp))
            return null;

        return idProp.ValueKind switch
        {
            JsonValueKind.Number when idProp.TryGetInt64(out var idNum) && idNum != 0 => idNum.ToString(),
            JsonValueKind.String when idProp.GetString() is { Length: > 0 } idStr && idStr != "0" => idStr,
            _ => null,
        };
    }
}
