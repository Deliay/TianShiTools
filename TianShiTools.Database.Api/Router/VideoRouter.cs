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

public static class VideoRouter
{
    private static bool TryResolveVideoFile(VfsBlock videoBlock, string rawPath, out FVFBlockFileInfo fileInfo)
    {
        var normalized = rawPath.Replace('\\', '/').TrimStart('/');
        if (videoBlock.TryGetFile(normalized, out fileInfo))
            return true;

        var candidate = normalized;
        if (candidate.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            candidate = Path.ChangeExtension(candidate, ".usm");
            if (videoBlock.TryGetFile(candidate, out fileInfo))
                return true;
        }
        else if (!candidate.EndsWith(".usm", StringComparison.OrdinalIgnoreCase))
        {
            candidate = $"{candidate}.usm";
            if (videoBlock.TryGetFile(candidate, out fileInfo))
                return true;
        }

        // Case-insensitive full path or basename fallback
        var suffix = candidate.Contains('/') ? candidate : $"/{candidate}";
        return videoBlock.TryGetFile(
            path => path.Equals(candidate, StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase),
            out fileInfo);
    }

    extension(WebApplication app)
    {
        public void RegisterVideoRouters()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<IVersionProvider>();

            app.MapGet("/vfs/Video/tree/{*folder}", ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    return Results.JsonAsFile(
                        videoBlock.Tree.GetFolders(folder ?? FileTree.Root),
                        fileName: $"vfs_video_tree_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-video-tree-{folder}",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Video目录树")
                .WithDescription("获取指定目录下的Video文件夹结构")
                .WithTags("Video");

            app.MapGet("/vfs/Video/files/{*folder}", ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    return Results.JsonAsFile(
                        videoBlock.Tree.GetFiles(folder ?? FileTree.Root),
                        fileName: $"vfs_video_files_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-video-files-{folder}",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Video文件列表")
                .WithDescription("获取指定目录下的所有Video文件列表")
                .WithTags("Video");

            app.MapGet("/vfs/Video/search/{*query}", ([FromRoute] string? query, CancellationToken cancellationToken) =>
                {
                    if (query is not { Length: > 0 } || !vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    try
                    {
                        var regex = new Regex(query, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
                            TimeSpan.FromSeconds(5));
                        var matches = videoBlock.Files.Where(f => regex.IsMatch(f)).Take(500);
                        return Results.JsonAsFile(
                            matches,
                            fileName: null,
                            etag: $"{bootstrapper.CurrentVersion}-video-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(query))}",
                            cancellationToken: cancellationToken);
                    }
                    catch (ArgumentException)
                    {
                        return Results.BadRequest("Invalid regular expression pattern.");
                    }
                })
                .WithName("Video文件搜索")
                .WithDescription("在Video块中按正则表达式搜索匹配的视频文件（最多返回500条）")
                .WithTags("Video");

            app.MapMethods("/vfs/Video/file/{*file}", [HttpMethods.Head], ([FromRoute] string? file) =>
                {
                    if (file is not { Length: > 0 }
                        || !vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock)
                        || !TryResolveVideoFile(videoBlock, file, out _))
                        return Results.NotFound();

                    return Results.Ok();
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Video");

            app.MapGet("/vfs/Video/file/{*file}", async (
                    HttpContext httpContext,
                    [FromRoute] string? file,
                    CancellationToken cancellationToken) =>
                {
                    if (file is not { Length: > 0 }
                        || !vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock)
                        || !TryResolveVideoFile(videoBlock, file, out var videoFileInfo))
                        return Results.NotFound();

                    var md5 = videoFileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var fileName = Path.ChangeExtension(Path.GetFileName(videoFileInfo.fileName), ".webm");
                    var webmStream = await videoFileInfo.ExtractVideoAsWebMAsync(videoBlock, cancellationToken)
                        .ConfigureAwait(false);

                    httpContext.Response.Headers.ContentDisposition =
                        new ContentDispositionHeaderValue("inline") { FileNameStar = fileName }.ToString();

                    return Results.File(
                        webmStream,
                        contentType: "video/webm",
                        entityTag: new EntityTagHeaderValue($"\"{bootstrapper.CurrentVersion}-{videoFileInfo.fileName}-{md5}\""),
                        enableRangeProcessing: true);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("Video文件提取")
                .WithDescription("从VFS Video块中提取USM视频并无损封装为浏览器可播放的WebM（支持HTTP Range）")
                .WithTags("Video");
        }
    }
}
