namespace TianShiTools.Database.Common.Endfield.GameVersion;

public readonly record struct EndfieldPackage(string url, string md5, string package_size);

public readonly record struct EndfieldPackages(
    EndfieldPackage[] packs,
    string total_size,
    string file_path,
    string url,
    string md5,
    string package_size,
    string file_id,
    string sub_channel,
    string game_file_md5);

public readonly record struct EndfieldLatestData(
    int action,
    string version,
    string request_version,
    EndfieldPackages pkg,
    object patch,
    int state,
    int launcher_action);

public readonly record struct EndfieldU8ExtraConfig(
    string envName,
    string launcherUrl,
    string appCode,
    string appType,
    string appId,
    string u8Root,
    string ageTips,
    string randStr
);

public readonly record struct EndfieldLatestResource(
    string name,
    string version,
    string path);

public readonly record struct EndfieldLatestResources(
    EndfieldLatestResource[] resources,
    string config,
    string res_version,
    string patch_index_path,
    string domain);

public readonly record struct EndfieldNetworkConfig(
    string hgage,
    string hggov,
    string u8root,
    bool gameclose,
    string netlogurl,
    string launcherurl);

public readonly record struct EndfieldGameConfig(bool enableHotUpdate);

public readonly record struct IndexFile(
    int index,
    string name,
    string hash,
    int size,
    int type,
    string md5,
    string? urlPath,
    int manifest
);

public readonly record struct VfsIndex(
    bool isInitial,
    List<IndexFile> files,
    object? types,
    string version,
    string rebootVersion
);
