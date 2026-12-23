using BydTools.VFS;
using BydTools.VFS.Pck;

namespace TianShiTools.Database.Cloudflare.Api.Indexing;

public sealed record BundleAssetShardEntry(
    string AssetPath,
    string BundleName,
    string Ext);

public sealed record AudioHashShardEntry(
    EVFSBlockType Block,
    string PckPath,
    long Offset,
    uint Size,
    uint LanguageId,
    PckSectorType SectorType,
    bool Encrypted,
    string[] Languages);

public sealed record CloudflareI18nSearchResult(string Table, string Path, long Id);
