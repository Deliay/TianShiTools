using System.Text;
using System.Text.RegularExpressions;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Api.Router;

public static class BundleRouter
{
    extension(WebApplication app)
    {
        public void RegisterBundleRouters()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<IVersionProvider>();
            
            app.MapGet("/vfs/Bundle/tree/{*folder}", ([FromRoute] string? folder, CancellationToken cancellationToken) => vfsDir.Manifest is not { } manifest
                    ? Results.NotFound()
                    : Results.JsonAsFile(manifest.GetFolders(folder ?? ""),
                        fileName: $"vfs_tree_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-tree-{folder}",
                        cancellationToken: cancellationToken)).CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Bundle目录树")
                .WithDescription("获取指定目录下的Bundle文件夹结构")
                .WithTags("Bundle");

            app.MapGet("/vfs/Bundle/files/{*folder}", ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                vfsDir.Manifest is not { } manifest || folder is not { Length: > 0 }
                    ? Results.NotFound()
                    : Results.JsonAsFile(manifest.GetFiles(folder),
                        fileName: $"vfs_files_{folder.Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-files-{folder}",
                        cancellationToken: cancellationToken)).CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Bundle文件列表")
                .WithDescription("获取指定目录下的所有Bundle文件列表")
                .WithTags("Bundle");

            app.MapGet("/vfs/Bundle/file/{*file}", async ([FromRoute] string? file, CancellationToken cancellationToken) =>
                {
                    if (vfsDir.Manifest is not { } manifest
                        || file is not { Length: > 0 }
                        || !manifest.TryGetAssetInfo(file, out var assetInfo)
                        || !ExtractContext.TryGetValue(assetInfo.Path.AsSpan(), out var extractContext)
                        || !manifest.TryGetFileBundleInfo(assetInfo, out var bundleFile)
                        || !vfsDir.TryGetValue(EVFSBlockType.Bundle, out var bundleBlock)
                        || !bundleBlock.TryGetFile($"Data/Bundles/Windows/{bundleFile.Name}", out var bundleFileInfo))
                        return Results.NotFound();

                    var md5 = bundleFileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var fileName = Path.ChangeExtension(Path.GetFileName(assetInfo.Path), extractContext.Ext);
                    var mineType = extractContext.MimeType;
                    var extractedStream = await bundleFileInfo.ExtractAsync(bundleBlock, assetInfo, cancellationToken);
                    return Results.File(
                        extractedStream,
                        mineType,
                        fileDownloadName: fileName,
                        entityTag: new EntityTagHeaderValue(
                            $"\"{bootstrapper.CurrentVersion}-{assetInfo.Path}-{md5}\""));
                }).CacheOutput(cfg => cfg.Expire(TimeSpan.FromDays(7)))
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("Bundle文件提取")
                .WithDescription("从Bundle中提取指定的单个文件")
                .WithTags("Bundle");

            app.MapGet("/vfs/Bundle/search/{*query}", ([FromRoute] string? query, [FromQuery] string? suffix, CancellationToken cancellationToken) =>
                {
                    if (vfsDir.Manifest is not { } manifest || query is not { Length: > 0 })
                        return Results.NotFound();

                    try
                    {
                        var regex = new Regex(query, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
                            TimeSpan.FromSeconds(5));
                        return Results.JsonAsFile(manifest.SearchFiles(regex, suffix).Take(500), null,
                            $"vfs-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(query))}-{Convert.ToBase64String(Encoding.UTF8.GetBytes(suffix ?? ""))}.json",
                            cancellationToken);
                    }
                    catch (ArgumentException)
                    {
                        return Results.BadRequest("Invalid regular expression pattern.");
                    }
                })
                .WithName("Bundle文件搜索")
                .WithDescription("在Bundle中搜索匹配的文件，支持正则表达式和后缀过滤")
                .WithTags("Bundle");

            var extractableTypesStr = string.Join(",", ExtractContext.Extensions);
            app.MapGet("/vfs/Bundle/extractable_types",
                    (CancellationToken cancellationToken) => Results.JsonAsFile(
                        ExtractContext.Extensions, "extractable_types.json",
                        $"{bootstrapper.CurrentVersion}-{extractableTypesStr}",
                        cancellationToken))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("可提取文件类型")
                .WithDescription("获取所有支持提取的文件类型列表")
                .WithTags("Bundle");
            app.MapGet("/vfs/extractable_types",
                    (CancellationToken cancellationToken) => Results.JsonAsFile(
                        ExtractContext.Extensions, "extractable_types.json",
                        $"{bootstrapper.CurrentVersion}-{extractableTypesStr}",
                        cancellationToken))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("可提取文件类型(deprecated)")
                .WithDescription("获取所有支持提取的文件类型列表(deprecated)")
                .WithTags("Bundle");

        }
    }
}