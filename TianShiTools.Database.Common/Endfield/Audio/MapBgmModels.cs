namespace TianShiTools.Database.Common.Endfield.Audio;

public sealed record SpaceshipMusicInfo(
    string ItemId,
    string AlbumId,
    int Order,
    int Duration,
    string MusicEvent,
    string? MusicEventSample,
    string? LevelId,
    string? NameId,
    string? Name,
    string? DecoDescId,
    string? DecoDesc,
    ulong? WemId);

public sealed record MapBgmSpaceshipRef(
    string ItemId,
    string? Name,
    string? DecoDesc,
    int Duration,
    ulong? WemId);

public sealed record MapBgmBranch(
    uint[] StatePath,
    uint AudioObjectId,
    uint[] WemIds);

public sealed record MapBgmModeEntry(
    string Mode,
    uint ModeStateId,
    uint? SwitchContainerId,
    uint[] SubGroupIds,
    List<MapBgmBranch> Branches,
    uint[] AllWemIds);

public sealed record MapBgmSummary(
    string LevelId,
    string? LevelNameId,
    string? LevelName,
    string? SwitchType,
    string? MusicMap,
    string[] InitEvents,
    MapBgmSpaceshipRef? SpaceshipMusic,
    int WemCount);

public sealed record MapBgmDetail(
    string LevelId,
    string? LevelNameId,
    string? LevelName,
    string? SwitchType,
    string? MusicMap,
    Dictionary<uint, uint> LevelStates,
    string[] InitEvents,
    uint[] InitEventHashes,
    uint? BattleMusicTriggerEvent,
    uint? CustomMusicModeBaseState,
    MapBgmSpaceshipRef? SpaceshipMusic,
    List<MapBgmModeEntry> Modes,
    uint[] AllWemIds);
