using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using Downloader;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using TianShiTools.AssetBundle;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Endfield.GameVersion;
using TianShiTools.Database.Api.Http;
using VfsBootstrapService = TianShiTools.Database.Api.Endfield.VfsBoostrapService;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, arg3) =>
    {
        document.Servers =
        [
            new OpenApiServer()
            {
                Url = "https://endfield-assets.fffdan.com/",
            },

            new OpenApiServer()
            {
                Url = "http://localhost:5298/",
            }
        ];
        return Task.CompletedTask;
    });
});
builder.Services.AddOutputCache();
builder.Services.AddAssetBundle();
builder.Services.AddDataTableManager();
builder.Services.AddSingleton<I18nSearchService>();
builder.Services.AddSingleton<GameVersionService>();
builder.Services.AddSingleton<VfsBootstrapService>();
builder.Services.AddTransient(_ => new DownloadService(new DownloadConfiguration()
{
    // split into 8 parts
    ChunkCount = 8,
    // download chunks as parallel (fast)        
    ParallelDownload = true,
    // cap concurrent connections to be a good citizen
    ParallelCount = 8,
    // retry transient network errors before giving up
    MaxTryAgainOnFailure = 5,
    // survive crashes/network drops with zero extra code
    EnableAutoResumeDownload = true,
    // cap RAM used for buffering (50MB)
    MaximumMemoryBufferBytes = 100 * 1024 * 1024,
    // fail early if there isn't enough disk space
    CheckDiskSizeBeforeDownload = true,
    // 0 = unlimited; set a value to limit speed B/s
    MaximumBytesPerSecond = 0,
    DownloadFileExtension = ".downloading"
}));
builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression();
builder.Services.AddCors((cfg) =>
    cfg.AddDefaultPolicy((policy) => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
builder.Services.AddExceptionHandler(cfg => cfg.ExceptionHandler = async req =>
{
    req.Response.StatusCode = StatusCodes.Status400BadRequest;
    var exceptionFeature = req.Features.Get<IExceptionHandlerPathFeature>();
    if (exceptionFeature?.Error is { } ex)
    {
        await req.Response.WriteAsync(ex.Message);
    }
    else
    {
        await req.Response.WriteAsync("An unknown error was thrown when processing your request.");
    }
});
builder.Services.AddOutputCache(cfg =>
{
    cfg.DefaultExpirationTimeSpan = TimeSpan.FromHours(2);
    cfg.AddBasePolicy(b => b.Expire(TimeSpan.FromHours(2)).Cache());
});
builder.Services.AddResponseCaching();

var app = builder.Build();

const int cacheExpireTimes = (int)TimeSpan.SecondsPerHour * 2;

var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
var tables = app.Services.GetRequiredService<TableManager>();
var bootstrapper = app.Services.GetRequiredService<VfsBootstrapService>();
var game = app.Services.GetRequiredService<GameVersionService>();
var extractableTypes = ExtractContext.Extensions;
var extractableTypesStr = string.Join(",", ExtractContext.Extensions);

await bootstrapper.PrepareAsync();
app.UseResponseCompression();
app.UseOutputCache();
app.UseResponseCaching();
app.MapOpenApi().CacheOutput();
app.MapScalarApiReference().CacheOutput();
app.UseExceptionHandler();
app.UseCors();

app.MapGet("/version",
        () => Results.TextAsFile(bootstrapper.CurrentVersion, "version.txt", $"{bootstrapper.CurrentVersion}-version"))
    .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(10)))
    .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 10)
    .WithName("游戏版本")
    .WithDescription("获取API对应的明日方舟终末地游戏版本")
    .WithTags("Game");

app.MapGet("/game/network-config", async () => Results.JsonAsFile(
        await game.GetNetworkConfigAsync(),
        "game-network-config.json",
        $"{bootstrapper.CurrentVersion}-network-config"))
    .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(10)))
    .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 10)
    .WithName("Game Network Config")
    .WithDescription("Game Network Config")
    .WithTags("Game");


app.MapGet("/game/game-config", async () => Results.JsonAsFile(
        await game.GetGameConfigAsync(),
        "game-game-config.json",
        $"{bootstrapper.CurrentVersion}-game-config"))
    .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(10)))
    .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 10)
    .WithName("Game Config")
    .WithDescription("Game Config")
    .WithTags("Game");

app.MapGet("/table", () => Results.JsonAsFile(tables.TableNames,
        fileName: "tables.json",
        etag: $"{bootstrapper.CurrentVersion}-tables"))
    .CacheOutput()
    .AddResponseCacheHeader(cacheExpireTimes)
    .WithName("数据表列表")
    .WithDescription("获取所有可用的数据表名称列表")
    .WithTags("DataTable");

app.MapGet("/table/{table}", ([FromRoute] string table) =>
    {
        if (!tables.HasTable(table)) return Results.NotFound();
        var data = tables.GetTableKeys(table);
        return Results.JsonAsFile(data,
            fileName: $"{table}_keys.json",
            etag: $"{bootstrapper.CurrentVersion}-{table}");
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("数据表键列表")
    .WithDescription("获取指定数据表的所有键值列表")
    .WithTags("DataTable");

app.MapGet("/table/{table}/brief", ([FromRoute] string table) =>
    {
        if (!tables.HasTable(table)) return Results.NotFound();

        return Results.JsonAsFile(tables.TableBriefItems(table),
            fileName: $"{table}_brief.json",
            etag: $"{bootstrapper.CurrentVersion}-{table}-brief");
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("数据表摘要")
    .WithDescription("获取指定数据表的摘要信息，仅部分表支持，如果返回404则是不支持")
    .WithTags("DataTable");

app.MapGet("/table/{table}/all", ([FromRoute] string table) =>
    {
        if (!tables.HasTable(table)) return Results.NotFound();

        return Results.JsonAsFile(tables.GetTableAllData(table),
            fileName: $"{table}.json",
            etag: $"{bootstrapper.CurrentVersion}-{table}-all");
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("数据表完整数据")
    .WithDescription("获取指定数据表的完整数据")
    .WithTags("DataTable");

app.MapGet("/table/{table}/{key}", ([FromRoute] string table, [FromRoute] string key) =>
    {
        if (!tables.HasTable(table)) return Results.NotFound();
        var data = tables.GetTableValue(table, key);
        return Results.JsonAsFile(data,
            fileName: $"{table}_{key}.json",
            etag: $"{bootstrapper.CurrentVersion}-{table}-{key}");
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("数据表单条记录")
    .WithDescription("获取指定数据表中指定键的单条记录数据")
    .WithTags("DataTable");

app.MapGet("/i18n", () => Results.JsonAsFile(
        tables.I18nTables.TableNames,
        "i18n.json",
        $"{bootstrapper.CurrentVersion}-i18n"))
    .WithName("国际化语言列表")
    .WithDescription("获取所有可用的国际化语言列表")
    .WithTags("I18n");

app.MapGet("/json-data/raw/{path}", ([FromRoute] string path) =>
    {
        if (!vfsDir.TryGetValue(EVFSBlockType.JsonData, out var jsonDataBlock)
            || vfsDir.Manifest is not { } manifest
            || !manifest.TryGetAssetInfo(path, out var assetInfo)
            || !jsonDataBlock.TryGetFile(path, out var fileInfo)) return Results.NotFound();
        
        var fileName = Path.GetFileName(path);
        var md5 = fileInfo.fileDataMD5.ToHexStringLittleEndian();
        var stream = fileInfo.Extract(jsonDataBlock, assetInfo);
        return Results.StreamAsFile(stream, fileName, $"Json-Raw-{bootstrapper.CurrentVersion}-{path}-{md5}");
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("获得单条json原始数据")
    .WithDescription("获得单条json原始数据（原始MemoryPack）")
    .WithTags("JsonData");

app.MapGet("/i18n/search/{searchTables}/{*criteria}", ([FromRoute] string criteria, [FromRoute] string searchTables) =>
    {
        try
        {
            var tableSet = searchTables == "all" ? null : new HashSet<string>(searchTables.Split(','));
            var tablesStr = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(tableSet ?? [])));
            var etag =
                $"{bootstrapper.CurrentVersion}-i18n-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(criteria))}-{tablesStr}";
            var searchService = app.Services.GetRequiredService<I18nSearchService>();
            var results = searchService.Search(criteria, tableSet);
            return Results.JsonAsFile(results,
                fileName: null,
                etag: etag);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(ex.Message);
        }
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("国际化文本搜索")
    .WithDescription("在指定的国际化表中搜索文本内容")
    .WithTags("I18n");

app.MapGet("/i18n/{locale}/{key}", ([FromRoute] string locale, [FromRoute] string key) =>
    {
        if (!tables.I18nTables.HasTable(locale)) return Results.NotFound();
        var data = tables.I18nTables.GetTableValue(locale, key);
        return data is null
            ? Results.NotFound()
            : Results.File(Encoding.UTF8.GetBytes($"{data}"),
                contentType: "text/plain",
                entityTag: new EntityTagHeaderValue($"\"{bootstrapper.CurrentVersion}-{locale}-{key}\""));
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("国际化文本查询")
    .WithDescription("根据语言和键值获取对应的国际化文本")
    .WithTags("I18n");


app.MapGet("/i18n/dict/{locale}/table/{table}/all", ([FromRoute] string locale, [FromRoute] string table) =>
    {
        if (!tables.HasTable(table)) return Results.NotFound();

        return Results.JsonAsFile(tables.GetTableAllTranslateDict(locale, table),
            fileName: $"language-dict-{locale}-{table}.json",
            etag: $"{bootstrapper.CurrentVersion}-{locale}-{table}-all");
    }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("某数据表完整数据所有语言字典")
    .WithDescription("获取指定数据表的完整数据的语言字典")
    .WithTags("I18n");

app.MapGet("/i18n/dict/{locale}/table/{table}/{key}",
        ([FromRoute] string locale, [FromRoute] string table, [FromRoute] string key) =>
        {
            if (!tables.I18nTables.HasTable(locale)
                || !tables.HasTable(table)) return Results.NotFound();
            var data = tables.GetTableKeyTranslateDict(locale, table, key);
            return Results.JsonAsFile(data,
                fileName: $"language-dict-{locale}-{table}_{key}.json",
                etag: $"{bootstrapper.CurrentVersion}-{locale}-{table}-{key}");
        }).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("数据表单条记录的语言字典")
    .WithDescription("获取数据表中指定键的单条记录数据的语言字典")
    .WithTags("I18n");

app.MapGet("/vfs", ()
        => Results.JsonAsFile(vfsDir.BlockTypes, $"vfs.json", $"{bootstrapper.CurrentVersion}-vfs"))
    .CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("VFS块类型列表")
    .WithDescription("获取虚拟文件系统中所有可用的块类型")
    .WithTags("Assets");

app.MapGet("/vfs/Bundle/tree/{*folder}", ([FromRoute] string? folder) => vfsDir.Manifest is not { } manifest
        ? Results.NotFound()
        : Results.JsonAsFile(manifest.GetFolders(folder ?? ""),
            fileName: $"vfs_tree_{(folder ?? "").Replace('/', '_')}.json",
            etag: $"{bootstrapper.CurrentVersion}-tree-{folder}")).CacheOutput()
    .AddResponseCacheHeader(cacheExpireTimes)
    .WithName("Bundle目录树")
    .WithDescription("获取指定目录下的Bundle文件夹结构")
    .WithTags("Assets");

app.MapGet("/vfs/Bundle/files/{*folder}", ([FromRoute] string? folder) =>
    vfsDir.Manifest is not { } manifest || folder is not { Length: > 0 }
        ? Results.NotFound()
        : Results.JsonAsFile(manifest.GetFiles(folder),
            fileName: $"vfs_files_{(folder ?? "").Replace('/', '_')}.json",
            etag: $"{bootstrapper.CurrentVersion}-files-{folder}")).CacheOutput()
    .AddResponseCacheHeader(cacheExpireTimes)
    .WithName("Bundle文件列表")
    .WithDescription("获取指定目录下的所有Bundle文件列表")
    .WithTags("Assets");

app.MapGet("/vfs/Bundle/file/{*file}", ([FromRoute] string? file) =>
    {
        if (vfsDir.Manifest is not { } manifest
            || file is not { Length: > 0 }
            || !manifest.TryGetAssetInfo(file, out var assetInfo)
            || !ExtractContext.TryGetValue(assetInfo.Path, out var extractContext)
            || !manifest.TryGetFileBundleInfo(assetInfo, out var bundleFile)
            || !vfsDir.TryGetValue(EVFSBlockType.Bundle, out var bundleBlock)
            || !bundleBlock.TryGetFile($"Data/Bundles/Windows/{bundleFile.Name}", out var bundleFileInfo))
            return Results.NotFound();

        var md5 = bundleFileInfo.fileDataMD5.ToHexStringLittleEndian();
        var fileName = Path.ChangeExtension(Path.GetFileName(assetInfo.Path), extractContext.Ext);
        var mineType = extractContext.MimeType;
        return Results.File(
            bundleFileInfo.Extract(bundleBlock, assetInfo),
            mineType,
            fileDownloadName: $"{fileName}",
            entityTag: new EntityTagHeaderValue($"\"{bootstrapper.CurrentVersion}-{assetInfo.Path}-{md5}\""));
    }).CacheOutput(cfg => cfg.Expire(TimeSpan.FromDays(7))).AddResponseCacheHeader(cacheExpireTimes * 12 * 7)
    .WithName("Bundle文件提取")
    .WithDescription("从Bundle中提取指定的单个文件")
    .WithTags("Assets");

app.MapGet("/vfs/Bundle/search/{*query}", ([FromRoute] string? query, [FromQuery] string? suffix) =>
    {
        if (vfsDir.Manifest is not { } manifest || query is not { Length: > 0 })
            return Results.NotFound();

        try
        {
            var regex = new Regex(query, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
                TimeSpan.FromSeconds(5));
            return Results.JsonAsFile(manifest.SearchFiles(regex, suffix).Take(50), null,
                $"vfs-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(query))}-{Convert.ToBase64String(Encoding.UTF8.GetBytes(suffix ?? ""))}.json");
        }
        catch (ArgumentException)
        {
            return Results.BadRequest("Invalid regular expression pattern.");
        }
    })
    .WithName("Bundle文件搜索")
    .WithDescription("在Bundle中搜索匹配的文件，支持正则表达式和后缀过滤")
    .WithTags("Assets");

app.MapGet("/vfs/extractable_types",
        () => Results.JsonAsFile(
            extractableTypes, "extractable_types.json", $"{bootstrapper.CurrentVersion}-{extractableTypesStr}"))
    .CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("可提取文件类型")
    .WithDescription("获取所有支持提取的文件类型列表")
    .WithTags("Assets");

app.MapGet("/vfs/{blockType}", ([FromRoute] string blockType) =>
    !Enum.TryParse<EVFSBlockType>(blockType, out var enumBlockType)
    || !vfsDir.TryGetValue(enumBlockType, out var vfsBlockType)
        ? Results.NotFound()
        : Results.JsonAsFile(vfsBlockType.Files,
            fileName: $"vfs_bundle_{(blockType)}.json",
            etag: $"{bootstrapper.CurrentVersion}-{blockType}")).CacheOutput().AddResponseCacheHeader(cacheExpireTimes)
    .WithName("VFS块文件列表")
    .WithDescription("获取指定VFS块类型下的所有文件列表")
    .WithTags("Assets");

app.Run();
return;
I18NTableList GetI18N() => tables.I18nTables;