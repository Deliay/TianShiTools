using System.Text;
using System.Text.RegularExpressions;
using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Cloudflare.Api.Router;

public static class CloudflareVideoRouter
{
    public static bool TryResolveVideoFile(VfsBlock videoBlock, string rawPath, out FVFBlockFileInfo fileInfo)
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
        if (string.IsNullOrWhiteSpace(rangeHeader)) return false;
        var trimmed = rangeHeader.Trim();
        if (trimmed.Equals("bytes=0-", StringComparison.OrdinalIgnoreCase)) return false;
        return trimmed.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase);
    }

    extension(WebApplication app)
    {
        public void RegisterCloudflareVideoRouters()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();
            var r2 = app.Services.GetRequiredService<R2StorageService>();

            app.MapGet("/vfs/Video/tree/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    return Results.JsonAsFile(
                        videoBlock.Tree.GetFolders(folder ?? FileTree.Root),
                        $"vfs_video_tree_{(folder ?? "").Replace('/', '_')}.json",
                        $"{bootstrapper.CurrentVersion}-video-tree-{folder}",
                        cancellationToken);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Video");

            app.MapGet("/vfs/Video/files/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    return Results.JsonAsFile(
                        videoBlock.Tree.GetFiles(folder ?? FileTree.Root),
                        $"vfs_video_files_{(folder ?? "").Replace('/', '_')}.json",
                        $"{bootstrapper.CurrentVersion}-video-files-{folder}",
                        cancellationToken);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Video");

            app.MapGet("/vfs/Video/search/{*query}", async ([FromRoute] string? query, CancellationToken cancellationToken) =>
                {
                    if (query is not { Length: > 0 }) return Results.NotFound();
                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock))
                        return Results.NotFound();

                    try
                    {
                        var regex = new Regex(query, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(5));
                        var matches = videoBlock.Files.Where(f => regex.IsMatch(f)).Take(500);
                        return Results.JsonAsFile(
                            matches,
                            null,
                            $"{bootstrapper.CurrentVersion}-video-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(query))}",
                            cancellationToken);
                    }
                    catch (ArgumentException)
                    {
                        return Results.BadRequest("Invalid regular expression pattern.");
                    }
                })
                .WithTags("Video");

            app.MapMethods("/vfs/Video/file/{*file}", [HttpMethods.Head],
                    async ([FromRoute] string? file, CancellationToken cancellationToken) =>
                    {
                        if (file is not { Length: > 0 }) return Results.NotFound();
                        await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                        if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock)
                            || !TryResolveVideoFile(videoBlock, file, out _))
                            return Results.NotFound();
                        return Results.Ok();
                    })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Video");

            // Cross-version shared track: videos stored under shared/video/{path}.webm
            app.MapGet("/vfs/Video/file/{*file}", async (
                    HttpContext httpContext,
                    [FromRoute] string? file,
                    CancellationToken cancellationToken) =>
                {
                    if (file is not { Length: > 0 }) return Results.NotFound();

                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock)
                        || !TryResolveVideoFile(videoBlock, file, out var videoFileInfo))
                        return Results.NotFound();

                    var md5 = videoFileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var fileName = Path.ChangeExtension(Path.GetFileName(videoFileInfo.fileName), ".webm");
                    var cacheKey = Path.ChangeExtension(videoFileInfo.fileName.Replace('\\', '/').TrimStart('/'), ".webm");
                    var sharedObjectKey = r2.BuildSharedKey("video", cacheKey);
                    var rangeHeader = httpContext.Request.Headers.Range.ToString();
                    var normalizedRange = string.IsNullOrWhiteSpace(rangeHeader) ? null : rangeHeader;

                    // 1. Fast path: shared R2 hit with native Range / 206 support
                    var cached = await r2.TryGetStreamAsync(
                        sharedObjectKey,
                        "video/webm",
                        normalizedRange,
                        cancellationToken).ConfigureAwait(false);

                    if (cached is not null)
                    {
                        httpContext.Response.Headers.AcceptRanges = "bytes";
                        httpContext.Response.Headers.ETag = $"\"{cached.ETag ?? md5}\"";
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

                    // 2. Mid-file range on cold miss: materialize seekable WebM on /tmp, upload to R2, and serve 206
                    if (IsMidFileRangeRequest(normalizedRange))
                    {
                        var webmStream = await videoFileInfo.ExtractVideoAsWebMAsync(videoBlock, cancellationToken)
                            .ConfigureAwait(false);
                        if (r2.IsEnabled && webmStream.CanSeek)
                        {
                            await r2.PutStreamAsync(sharedObjectKey, webmStream, "video/webm", cancellationToken)
                                .ConfigureAwait(false);
                            webmStream.Position = 0;
                        }

                        httpContext.Response.Headers.ContentDisposition =
                            new ContentDispositionHeaderValue("inline") { FileNameStar = fileName }.ToString();

                        return Results.File(
                            webmStream,
                            contentType: "video/webm",
                            entityTag: new EntityTagHeaderValue($"\"{md5}\""),
                            enableRangeProcessing: true);
                    }

                    // 3. Full or bytes=0- on cold miss: live-stream directly for sub-second TTFB
                    //    (Edge Worker enqueues Cloudflare Queue -> POST /internal/warm-video to persist seekable WebM to R2)
                    httpContext.Response.StatusCode = StatusCodes.Status200OK;
                    httpContext.Response.ContentType = "video/webm";
                    httpContext.Response.Headers.ETag = $"\"{md5}\"";
                    httpContext.Response.Headers.ContentDisposition =
                        new ContentDispositionHeaderValue("inline") { FileNameStar = fileName }.ToString();

                    await videoFileInfo.StreamVideoAsWebMAsync(videoBlock, httpContext.Response.Body, cancellationToken)
                        .ConfigureAwait(false);

                    return Results.Empty;
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Video");
        }
    }
}
