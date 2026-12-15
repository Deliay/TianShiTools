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
using TianShiTools.Database.Direct.Api.Cache;
using TianShiTools.Database.Direct.Api.Cdn;

namespace TianShiTools.Database.Direct.Api.Router;

public static class DirectVideoRouter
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

        var suffix = candidate.Contains('/') ? candidate : $"/{candidate}";
        return videoBlock.TryGetFile(
            path => path.Equals(candidate, StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase),
            out fileInfo);
    }

    private static bool IsMidFileRangeRequest(string? rangeHeader)
    {
        if (string.IsNullOrWhiteSpace(rangeHeader))
            return false;

        // Treat "bytes=0-" (standard ffplay/browser initial probe) as a full sequential read
        // so cold cache misses can live-stream immediately with sub-second TTFB.
        var trimmed = rangeHeader.Trim();
        if (trimmed.Equals("bytes=0-", StringComparison.OrdinalIgnoreCase))
            return false;

        return trimmed.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase);
    }

    extension(WebApplication app)
    {
        public void RegisterDirectVideoRouters()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<CdnVfsBootstrapService>();
            var versionProvider = app.Services.GetRequiredService<IVersionProvider>();
            var s3Cache = app.Services.GetRequiredService<S3CacheService>();
            var appLifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();

            app.MapGet("/vfs/Video/tree/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    return Results.JsonAsFile(
                        videoBlock.Tree.GetFolders(folder ?? FileTree.Root),
                        fileName: $"vfs_video_tree_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{versionProvider.CurrentVersion}-video-tree-{folder}",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Video目录树")
                .WithDescription("获取指定目录下的Video文件夹结构")
                .WithTags("Video");

            app.MapGet("/vfs/Video/files/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    return Results.JsonAsFile(
                        videoBlock.Tree.GetFiles(folder ?? FileTree.Root),
                        fileName: $"vfs_video_files_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{versionProvider.CurrentVersion}-video-files-{folder}",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Video文件列表")
                .WithDescription("获取指定目录下的所有Video文件列表")
                .WithTags("Video");

            app.MapGet("/vfs/Video/search/{*query}", async ([FromRoute] string? query, CancellationToken cancellationToken) =>
                {
                    if (query is not { Length: > 0 })
                        return Results.NotFound();

                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    try
                    {
                        var regex = new Regex(query, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
                            TimeSpan.FromSeconds(5));
                        var matches = videoBlock.Files.Where(f => regex.IsMatch(f)).Take(500);
                        return Results.JsonAsFile(
                            matches,
                            fileName: null,
                            etag: $"{versionProvider.CurrentVersion}-video-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(query))}",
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

            app.MapMethods("/vfs/Video/file/{*file}", [HttpMethods.Head],
                    async ([FromRoute] string? file, CancellationToken cancellationToken) =>
                    {
                        if (file is not { Length: > 0 })
                            return Results.NotFound();

                        await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                        if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock)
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
                    if (file is not { Length: > 0 })
                        return Results.NotFound();

                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock)
                        || !TryResolveVideoFile(videoBlock, file, out var videoFileInfo))
                        return Results.NotFound();

                    var version = versionProvider.CurrentVersion;
                    var md5 = videoFileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var fileName = Path.ChangeExtension(Path.GetFileName(videoFileInfo.fileName), ".webm");
                    var cacheKey = Path.ChangeExtension(videoFileInfo.fileName.Replace('\\', '/').TrimStart('/'), ".webm");
                    var rangeHeader = httpContext.Request.Headers.Range.ToString();
                    var normalizedRange = string.IsNullOrWhiteSpace(rangeHeader) ? null : rangeHeader;

                    // 1. Fast path: S3 cache hit (supports native S3 Range / 206 Partial Content)
                    var cached = await s3Cache.TryGetStreamAsync(
                        version,
                        category: "video",
                        key: cacheKey,
                        defaultContentType: "video/webm",
                        rangeHeader: normalizedRange,
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (cached is not null)
                    {
                        var cachedEtag = cached.ETag is { Length: > 0 }
                            ? cached.ETag
                            : $"{version}-{videoFileInfo.fileName}-{md5}";

                        httpContext.Response.Headers.AcceptRanges = "bytes";
                        httpContext.Response.Headers.ETag = $"\"{cachedEtag}\"";
                        httpContext.Response.Headers.ContentDisposition =
                            new ContentDispositionHeaderValue("inline") { FileNameStar = fileName }.ToString();
                        if (cached.ContentLength.HasValue)
                            httpContext.Response.ContentLength = cached.ContentLength.Value;

                        if (cached.IsPartialContent)
                        {
                            httpContext.Response.StatusCode = StatusCodes.Status206PartialContent;
                            if (!string.IsNullOrWhiteSpace(cached.ContentRange))
                                httpContext.Response.Headers.ContentRange = cached.ContentRange;
                        }

                        httpContext.Response.ContentType = cached.ContentType;
                        await using (cached.Content.ConfigureAwait(false))
                        {
                            await cached.Content.CopyToAsync(httpContext.Response.Body, cancellationToken)
                                .ConfigureAwait(false);
                        }

                        return Results.Empty;
                    }

                    // 2. Cold cache miss: trigger deduplicated background S3 warm-up (seekable WebM with Cues)
                    if (s3Cache.IsEnabled)
                    {
                        var capturedFile = videoFileInfo;
                        var capturedBlock = videoBlock;
                        s3Cache.EnqueueBackgroundStreamCache(
                            version,
                            category: "video",
                            key: cacheKey,
                            contentType: "video/webm",
                            factory: async ct => await capturedFile.ExtractVideoAsWebMAsync(capturedBlock, ct)
                                .ConfigureAwait(false),
                            shutdownToken: appLifetime.ApplicationStopping);
                    }

                    var etagValue = $"{version}-{videoFileInfo.fileName}-{md5}";

                    // 3a. Mid-file byte range on cold cache: materialize seekable WebM (single CDN GET) and serve 206
                    if (IsMidFileRangeRequest(normalizedRange))
                    {
                        var webmStream = await videoFileInfo.ExtractVideoAsWebMAsync(videoBlock, cancellationToken)
                            .ConfigureAwait(false);

                        httpContext.Response.Headers.ContentDisposition =
                            new ContentDispositionHeaderValue("inline") { FileNameStar = fileName }.ToString();

                        return Results.File(
                            webmStream,
                            contentType: "video/webm",
                            entityTag: new EntityTagHeaderValue($"\"{etagValue}\""),
                            enableRangeProcessing: true);
                    }

                    // 3b. Full request or "bytes=0-": live-stream WebM directly from single CDN GET for sub-second TTFB
                    httpContext.Response.StatusCode = StatusCodes.Status200OK;
                    httpContext.Response.ContentType = "video/webm";
                    httpContext.Response.Headers.ETag = $"\"{etagValue}\"";
                    httpContext.Response.Headers.ContentDisposition =
                        new ContentDispositionHeaderValue("inline") { FileNameStar = fileName }.ToString();

                    await videoFileInfo.StreamVideoAsWebMAsync(videoBlock, httpContext.Response.Body, cancellationToken)
                        .ConfigureAwait(false);

                    return Results.Empty;
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("Video文件提取")
                .WithDescription("从CDN Video块中提取USM视频并无损封装为浏览器可播放的WebM（支持流式S3缓存与HTTP Range）")
                .WithTags("Video");
        }
    }
}
