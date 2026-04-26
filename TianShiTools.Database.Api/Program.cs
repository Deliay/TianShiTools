using System.Text;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.AssetBundle;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Endfield.GameVersion;
using TianShiTools.Database.Api.Http;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddOutputCache();
builder.Services.AddAssetBundle();
builder.Services.AddAllDataTableFromVfs();
builder.Services.AddSingleton<DataTableList>();
builder.Services.AddSingleton<I18NTableList>();
builder.Services.AddSingleton<GameVersionService>();
builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression();
builder.Services.AddOutputCache(cfg =>
{
    cfg.DefaultExpirationTimeSpan = TimeSpan.FromDays(30);
    cfg.AddBasePolicy(b => b.Expire(TimeSpan.FromDays(30)).Cache());
});
builder.Services.AddResponseCaching(cfg =>
{
    
});

var app = builder.Build();

app.Services.InitializeVfsManager();
app.Services.InitializeAllDataTables();
app.UseResponseCompression();
app.UseOutputCache();
app.UseResponseCaching();
app.MapOpenApi();

var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
var tables = app.Services.GetRequiredService<DataTableList>();
var i18n = app.Services.GetRequiredService<I18NTableList>();
var versions = app.Services.GetRequiredService<GameVersionService>();
var gameVersion = await versions.GetGameVersionAsync();

app.MapGet("/version", () => gameVersion)
    .AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/table", () =>
{
    return Results.JsonAsFile(tables.TableNames, 
        fileName: "tables.json", 
        etag: $"{gameVersion}-tables");
}).CacheOutput().AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/table/{table}", ([FromRoute] string table) =>
{
    if (!tables.HasTable(table)) return Results.NotFound();
    var data = tables.GetTableKeys(table);
    return Results.JsonAsFile(data, 
        fileName: $"{table}_keys.json", 
        etag: $"{gameVersion}-{table}");
}).CacheOutput().AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/table/{table}/{key}", ([FromRoute] string table, [FromRoute] string key) =>
{
    if (!tables.HasTable(table)) return Results.NotFound();
    var data = tables.GetTableValue(table, key);
    return Results.JsonAsFile(data, 
        fileName: $"{table}_{key}.json", 
        etag: $"{gameVersion}-{table}-{key}");
}).AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/i18n", () => Results.JsonAsFile(i18n.TableNames, "i18n.json", $"{gameVersion}-i18n"));

app.MapGet("/i18n/{locale}/{key}", ([FromRoute] string locale, [FromRoute] string key) =>
{
    if (!i18n.HasTable(locale)) return Results.NotFound();
    var data = i18n.GetTableValue(locale, key);
    return data is null
        ? Results.NotFound()
        : Results.File(Encoding.UTF8.GetBytes($"{data}"),
            contentType: "text/plain",
            lastModified: DateTimeOffset.MinValue,
            entityTag: new EntityTagHeaderValue($"\"{gameVersion}-{locale}-{key}\""));
}).AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/vfs", () 
        => Results.JsonAsFile(vfsDir.BlockTypes, $"vfs.json", $"{gameVersion}-vfs"))
    .AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/vfs/Bundle/tree/{*folder}", ([FromRoute] string? folder) => vfsDir.Manifest is not { } manifest
    ? Results.NotFound()
    : Results.JsonAsFile(manifest.GetFolders(folder ?? ""),
        fileName: $"vfs_tree_{(folder ?? "").Replace('/', '_')}.json",
        etag: $"{gameVersion}-tree-{folder}")).AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/vfs/Bundle/files/{*folder}", ([FromRoute] string? folder) => vfsDir.Manifest is not {} manifest || folder is not { Length: > 0 } 
    ? Results.NotFound()
    : Results.JsonAsFile(manifest.GetFiles(folder), 
        fileName: $"vfs_files_{(folder ?? "").Replace('/', '_')}.json",
        etag: $"{gameVersion}-files-{folder}")).AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/vfs/Bundle/file/{*file}", ([FromRoute] string? file) =>
{
    if (vfsDir.Manifest is not {} manifest 
        || file is not { Length: > 0 } 
        || !manifest.TryGetAssetInfo(file, out var assetInfo)
        || !assetInfo.IsExtractSupported()
        || !manifest.TryGetFileBundleInfo(assetInfo, out var bundleFile)
        || !vfsDir.TryGetValue(EVFSBlockType.Bundle, out var bundleBlock)
        || !bundleBlock.TryGetFile($"Data/Bundles/Windows/{bundleFile.Name}", out var bundleFileInfo)) return Results.NotFound();
    
    var md5 = bundleFileInfo.fileDataMD5.ToHexStringLittleEndian();
    var fileName = Path.ChangeExtension(Path.GetFileName(assetInfo.Path), assetInfo.GetExtension());
    var mineType = assetInfo.GetMineType();
    return Results.File(
        bundleFileInfo.Extract(bundleBlock, assetInfo), 
        mineType, 
        fileDownloadName: $"{fileName}",
        entityTag: new EntityTagHeaderValue($"\"{gameVersion}-{assetInfo.Path}-{md5}\""));
}).AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.MapGet("/vfs/{blockType}", ([FromRoute] string blockType) => 
    !Enum.TryParse<EVFSBlockType>(blockType, out var enumBlockType)
    || !vfsDir.TryGetValue(enumBlockType, out var vfsBlockType)
        ? Results.NotFound() 
        : Results.JsonAsFile(vfsBlockType.Files,
            fileName: $"vfs_bundle_{(blockType)}.json",
            etag: $"{gameVersion}-{blockType}")).AddResponseCacheHeader((int)TimeSpan.SecondsPerDay * 30);

app.Run();
