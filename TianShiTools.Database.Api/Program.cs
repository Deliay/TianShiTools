using System.Text.Json;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api;
using TianShiTools.Database.Api.Endfield.GameVersion;
using TianShiTools.Database.Api.Http;
using TianShiTools.Database.Endfield.Extensions;

var builder = WebApplication.CreateBuilder(args);

var path = Environment.GetEnvironmentVariable("ENDFIELD_TABLE_CFG_PATH")
           ?? throw new ArgumentException("Environment variable ENDFIELD_TABLE_CFG_PATH is not defined");

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddOutputCache();
await builder.Services.AddAllDataTable(path);
builder.Services.AddSingleton(await VfsManager.CreateAsync());
builder.Services.AddSingleton<DataTableList>();
builder.Services.AddSingleton<GameVersionService>();
builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression();

var app = builder.Build();
app.UseResponseCompression();
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

var tables = app.Services.GetRequiredService<DataTableList>();
var versions = app.Services.GetRequiredService<GameVersionService>();
var vfs = app.Services.GetRequiredService<VfsManager>();

var gameVersion = await versions.GetGameVersionAsync();

app.MapGet("/version", () => gameVersion);

app.MapGet("/table/{table}", ([FromRoute] string table) =>
{
    if (!tables.HasTable(table)) return Results.NotFound();
    var data = tables.GetTableKeys(table);
    return Results.JsonAsFile(data, 
        fileName: $"{table}_keys.json", 
        etag: $"{gameVersion}-{table}");
});

app.MapGet("/table/{table}/{key}", ([FromRoute] string table, [FromRoute] string key) =>
{
    if (!tables.HasTable(table)) return Results.NotFound();
    var data = tables.GetTableValue(table, key);
    return Results.JsonAsFile(data, 
        fileName: $"{table}_{key}.json", 
        etag: $"{gameVersion}-{table}-{key}");
});

app.MapGet("/vfs", () => vfs.Directories);

app.MapGet("/vfs/{dir}", ([FromRoute] string dir) =>
{
    return !vfs.TryGetValue(dir, out var vfsDir) 
        ? Results.NotFound() 
        : Results.JsonAsFile(vfsDir.BlockTypes, $"vfs_{dir}.json", $"{gameVersion}-vfs-{dir}");
});

app.MapGet("/vfs/{dir}/Bundle/tree/{*folder}", ([FromRoute] string dir, [FromRoute] string? folder) =>
{
    return !vfs.TryGetValue(dir, out var vfsDir) || vfsDir.Manifest is not {} manifest 
        ? Results.NotFound()
        : Results.JsonAsFile(manifest.GetFolders(folder ?? ""), 
            fileName: $"vfs_{dir}_tree_{(folder ?? "").Replace('/', '_')}.json",
            etag: $"{gameVersion}-{dir}-tree-{folder}");
});

app.MapGet("/vfs/{dir}/Bundle/files/{*folder}", ([FromRoute] string dir, [FromRoute] string? folder) =>
{
    return !vfs.TryGetValue(dir, out var vfsDir) || vfsDir.Manifest is not {} manifest || folder is not { Length: > 0 } 
        ? Results.NotFound()
        : Results.JsonAsFile(manifest.GetFiles(folder), 
            fileName: $"vfs_{dir}_files_{(folder ?? "").Replace('/', '_')}.json",
            etag: $"{gameVersion}-{dir}-files-{folder}");
});

app.MapGet("/vfs/{dir}/Bundle/file/{*file}", ([FromRoute] string dir, [FromRoute] string? file) =>
{
    if (!vfs.TryGetValue(dir, out var vfsDir) 
        || vfsDir.Manifest is not {} manifest 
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
});

app.MapGet("/vfs/{dir}/{blockType}", ([FromRoute] string dir, [FromRoute] string blockType) =>
{
    return !vfs.TryGetValue(dir, out var vfsDir) 
    || !Enum.TryParse<EVFSBlockType>(blockType, out var enumBlockType)
    || !vfsDir.TryGetValue(enumBlockType, out var vfsBlockType)
        ? Results.NotFound() 
        : Results.JsonAsFile(vfsBlockType.Files,
            fileName: $"vfs_{dir}_bundle_{(blockType)}.json",
            etag: $"{gameVersion}-{dir}-{blockType}");
});

app.Run();
