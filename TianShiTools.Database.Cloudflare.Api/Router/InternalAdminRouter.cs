using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Storage;

namespace TianShiTools.Database.Cloudflare.Api.Router;

public sealed record WarmVideoRequest(string File);

/// <summary>
/// Internal orchestration endpoints invoked by Cloudflare Workflows and Queues:
/// - <c>POST /internal/preload</c>: Refreshes game version and runs low-memory disk-backed preload + shard generation.
/// - <c>POST /internal/warm-video</c>: Materializes seekable WebM with Cues on /tmp and uploads to R2 shared track.
/// - <c>DELETE /internal/cache/{*key}</c>: Deletes a specific R2 object key (for manual or MD5-diff invalidation).
/// </summary>
public static class InternalAdminRouter
{
    private static bool IsAuthorized(HttpContext ctx, string configuredToken)
    {
        if (string.IsNullOrWhiteSpace(configuredToken))
            return true;

        if (ctx.Request.Headers.TryGetValue("X-Internal-Token", out var headerToken)
            && string.Equals(headerToken.ToString(), configuredToken, StringComparison.Ordinal))
        {
            return true;
        }

        var auth = ctx.Request.Headers.Authorization.ToString();
        return auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
               && string.Equals(auth[7..].Trim(), configuredToken, StringComparison.Ordinal);
    }

    extension(WebApplication app)
    {
        public void RegisterInternalAdminRouters()
        {
            var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var r2 = app.Services.GetRequiredService<R2StorageService>();
            var apiOptions = app.Services.GetRequiredService<IOptions<CloudflareApiOptions>>().Value;

            app.MapPost("/internal/preload", async (HttpContext ctx, CancellationToken cancellationToken) =>
                {
                    if (!IsAuthorized(ctx, apiOptions.InternalApiToken))
                        return Results.Unauthorized();

                    var summary = await bootstrapper.PreloadLatestVersionAsync(cancellationToken).ConfigureAwait(false);
                    return Results.Ok(summary);
                })
                .WithTags("Internal");

            app.MapPost("/internal/unpack-tables", async (HttpContext ctx, CancellationToken cancellationToken) =>
                {
                    if (!IsAuthorized(ctx, apiOptions.InternalApiToken))
                        return Results.Unauthorized();

                    var result = await bootstrapper.UnpackAllTablesForLatestVersionAsync(cancellationToken).ConfigureAwait(false);
                    return Results.Ok(result);
                })
                .WithTags("Internal");

            app.MapPost("/internal/warm-video", async (
                    HttpContext ctx,
                    [FromBody] WarmVideoRequest req,
                    CancellationToken cancellationToken) =>
                {
                    if (!IsAuthorized(ctx, apiOptions.InternalApiToken))
                        return Results.Unauthorized();

                    if (string.IsNullOrWhiteSpace(req.File))
                        return Results.BadRequest("Missing 'file' field.");

                    await bootstrapper.EnsureVideoReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Video, out var videoBlock)
                        || !CloudflareVideoRouter.TryResolveVideoFile(videoBlock, req.File, out var videoFileInfo))
                    {
                        return Results.NotFound();
                    }

                    var cacheKey = Path.ChangeExtension(videoFileInfo.fileName.Replace('\\', '/').TrimStart('/'), ".webm");
                    var sharedObjectKey = r2.BuildSharedKey("video", cacheKey);

                    if (await r2.ExistsAsync(sharedObjectKey, cancellationToken).ConfigureAwait(false))
                        return Results.Ok(new { key = sharedObjectKey, status = "already_cached" });

                    await using var webmStream = await videoFileInfo.ExtractVideoAsWebMAsync(videoBlock, cancellationToken)
                        .ConfigureAwait(false);
                    var etag = await r2.PutStreamAsync(sharedObjectKey, webmStream, "video/webm", cancellationToken)
                        .ConfigureAwait(false);

                    return Results.Ok(new { key = sharedObjectKey, status = "uploaded", etag });
                })
                .WithTags("Internal");

            app.MapDelete("/internal/cache/{*key}", async (
                    HttpContext ctx,
                    [FromRoute] string key,
                    CancellationToken cancellationToken) =>
                {
                    if (!IsAuthorized(ctx, apiOptions.InternalApiToken))
                        return Results.Unauthorized();

                    var deleted = await r2.DeleteObjectAsync(key.TrimStart('/'), cancellationToken).ConfigureAwait(false);
                    return deleted ? Results.Ok(new { key, deleted = true }) : Results.StatusCode(StatusCodes.Status502BadGateway);
                })
                .WithTags("Internal");
        }
    }
}
