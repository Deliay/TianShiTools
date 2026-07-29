using System.Text;
using System.Text.RegularExpressions;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Http;

namespace TianShiTools.Database.Api.Router;

public static class VfsRouter
{
    extension(WebApplication app)
    {
        public void RegisterVfsRouter()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<VfsBoostrapService>();
            app.MapGet("/json-data-raw/{*path}", ([FromRoute] string path) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.JsonData, out var jsonDataBlock)
                        || !jsonDataBlock.TryGetFile(path, out var fileInfo)) return Results.NotFound();

                    var fileName = Path.GetFileName(path);
                    var md5 = fileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var stream = jsonDataBlock.OpenVfsFulfilledStream(in fileInfo);
                    return Results.StreamAsFile(stream, fileName,
                        $"Json-Raw-{bootstrapper.CurrentVersion}-{path}-{md5}");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得单条json原始数据")
                .WithDescription("获得单条json原始数据（原始MemoryPack）")
                .WithTags("JsonData");

            app.MapGet("/vfs", ()
                    => Results.JsonAsFile(vfsDir.BlockTypes, $"vfs.json", $"{bootstrapper.CurrentVersion}-vfs"))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("VFS块类型列表")
                .WithDescription("获取虚拟文件系统中所有可用的块类型")
                .WithTags("Assets");

            app.MapGet("/vfs/Bundle/tree/{*folder}", ([FromRoute] string? folder) => vfsDir.Manifest is not { } manifest
                    ? Results.NotFound()
                    : Results.JsonAsFile(manifest.GetFolders(folder ?? ""),
                        fileName: $"vfs_tree_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-tree-{folder}")).CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Bundle目录树")
                .WithDescription("获取指定目录下的Bundle文件夹结构")
                .WithTags("Assets");

            app.MapGet("/vfs/Bundle/files/{*folder}", ([FromRoute] string? folder) =>
                vfsDir.Manifest is not { } manifest || folder is not { Length: > 0 }
                    ? Results.NotFound()
                    : Results.JsonAsFile(manifest.GetFiles(folder),
                        fileName: $"vfs_files_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-files-{folder}")).CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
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
                        entityTag: new EntityTagHeaderValue(
                            $"\"{bootstrapper.CurrentVersion}-{assetInfo.Path}-{md5}\""));
                }).CacheOutput(cfg => cfg.Expire(TimeSpan.FromDays(7)))
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes * 12 * 7)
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
                        return Results.JsonAsFile(manifest.SearchFiles(regex, suffix).Take(500), null,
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

            var extractableTypesStr = string.Join(",", ExtractContext.Extensions);
            app.MapGet("/vfs/extractable_types",
                    () => Results.JsonAsFile(
                        ExtractContext.Extensions, "extractable_types.json",
                        $"{bootstrapper.CurrentVersion}-{extractableTypesStr}"))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("可提取文件类型")
                .WithDescription("获取所有支持提取的文件类型列表")
                .WithTags("Assets");

            app.MapGet("/vfs/{blockType}", ([FromRoute] string blockType) =>
                !Enum.TryParse<EVFSBlockType>(blockType, out var enumBlockType)
                || !vfsDir.TryGetValue(enumBlockType, out var vfsBlockType)
                    ? Results.NotFound()
                    : Results.JsonAsFile(vfsBlockType.Files,
                        fileName: $"vfs_bundle_{(blockType)}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{blockType}")).CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("VFS块文件列表")
                .WithDescription("获取指定VFS块类型下的所有文件列表")
                .WithTags("Assets");
        }
    }
}