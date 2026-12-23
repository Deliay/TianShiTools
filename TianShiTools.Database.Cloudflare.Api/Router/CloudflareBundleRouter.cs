using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.AssetBundle.Unity;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Indexing;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Cloudflare.Api.Router;

public static class CloudflareBundleRouter
{
    extension(WebApplication app)
    {
        public void RegisterCloudflareBundleRouters()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();
            var r2 = app.Services.GetRequiredService<R2StorageService>();
            var shardedIndex = app.Services.GetRequiredService<ShardedIndexService>();

            app.MapGet("/vfs/Bundle/tree/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var folderKey = ShardHash.ComputeFolderKey(folder);

                    var cached = await r2.TryGetStreamAsync(
                        r2.BuildVersionedKey(version, "vfs/bundle/tree", $"{folderKey}.json"),
                        "application/json",
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    if (cached is null)
                    {
                        await bootstrapper.EnsureBundleShardedIndexesBuiltAsync(cancellationToken).ConfigureAwait(false);
                        cached = await r2.TryGetStreamAsync(
                            r2.BuildVersionedKey(version, "vfs/bundle/tree", $"{folderKey}.json"),
                            "application/json",
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                    }

                    return cached is null
                        ? Results.NotFound()
                        : Results.StreamAsFile(
                            cached.Content,
                            $"vfs_tree_{(folder ?? "").Replace('/', '_')}.json",
                            etag: cached.ETag ?? $"{version}-tree-{folderKey}",
                            contentType: cached.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Bundle");

            app.MapGet("/vfs/Bundle/files/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    if (folder is not { Length: > 0 }) return Results.NotFound();
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var folderKey = ShardHash.ComputeFolderKey(folder);

                    var cached = await r2.TryGetStreamAsync(
                        r2.BuildVersionedKey(version, "vfs/bundle/files", $"{folderKey}.json"),
                        "application/json",
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    if (cached is null)
                    {
                        await bootstrapper.EnsureBundleShardedIndexesBuiltAsync(cancellationToken).ConfigureAwait(false);
                        cached = await r2.TryGetStreamAsync(
                            r2.BuildVersionedKey(version, "vfs/bundle/files", $"{folderKey}.json"),
                            "application/json",
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                    }

                    return cached is null
                        ? Results.NotFound()
                        : Results.StreamAsFile(
                            cached.Content,
                            $"vfs_files_{folder.Replace('/', '_')}.json",
                            etag: cached.ETag ?? $"{version}-files-{folderKey}",
                            contentType: cached.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Bundle");

            // Cross-version shared track: images persist across game versions under shared/bundle/{assetPath}.webp
            app.MapGet("/vfs/Bundle/file/{*file}", async ([FromRoute] string? file, CancellationToken cancellationToken) =>
                {
                    if (file is not { Length: > 0 }) return Results.NotFound();
                    var normalizedFile = file.Replace('\\', '/').TrimStart('/');
                    if (!ExtractContext.TryGetValue(normalizedFile.AsSpan(), out var extractContext))
                        return Results.NotFound();

                    var cacheKey = Path.ChangeExtension(normalizedFile, extractContext.Ext);
                    var sharedObjectKey = r2.BuildSharedKey("bundle", cacheKey);
                    var fileName = Path.ChangeExtension(Path.GetFileName(normalizedFile), extractContext.Ext);

                    // 1. Fast path: cross-version R2 shared hit (zero VFS / manifest work)
                    var hit = await r2.TryGetStreamAsync(sharedObjectKey, extractContext.MimeType, cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    if (hit is not null)
                    {
                        return Results.File(
                            hit.Content,
                            hit.ContentType,
                            fileDownloadName: fileName,
                            entityTag: new EntityTagHeaderValue($"\"{hit.ETag ?? cacheKey}\""));
                    }

                    // 2. Cold miss: resolve BundleName via tiny R2 shard first (avoids loading manifest.hgmmap into RAM)
                    await bootstrapper.EnsureBundleBlockReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    string? bundleName = null;
                    string resolvedAssetPath = normalizedFile;

                    var shardEntry = await shardedIndex.TryGetBundleAssetFromShardAsync(version, normalizedFile, cancellationToken)
                        .ConfigureAwait(false);
                    if (shardEntry is null)
                    {
                        // Stream-build R2 asset shards from /tmp without ever loading VfsManifest into RAM
                        await bootstrapper.EnsureBundleAssetShardsBuiltAsync(cancellationToken).ConfigureAwait(false);
                        shardEntry = await shardedIndex.TryGetBundleAssetFromShardAsync(version, normalizedFile, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    if (shardEntry is not null)
                    {
                        bundleName = shardEntry.BundleName;
                        resolvedAssetPath = shardEntry.AssetPath;
                    }

                    if (bundleName is null
                        || !vfsDir.TryGetValue(EVFSBlockType.Bundle, out var bundleBlock)
                        || !bundleBlock.TryGetFile($"Data/Bundles/Windows/{bundleName}", out var bundleFileInfo))
                    {
                        return Results.NotFound();
                    }

                    var md5 = bundleFileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var result = await r2.GetOrCreateStreamAsync(
                        sharedObjectKey,
                        extractContext.MimeType,
                        async ct =>
                        {
                            await using var bundleStream = bundleBlock.OpenVfsExtractStream(in bundleFileInfo);
                            using var bundle = await UnityBundle.OpenAsync(bundleStream, bundleFileInfo.fileName, ct)
                                .ConfigureAwait(false);

                            var targetName = Path.GetFileNameWithoutExtension(resolvedAssetPath);
                            var texture = bundle.FindTexture(targetName);
                            if (texture is null) return null;

                            var spill = r2.CreateSpillStream("tianshi-webp-");
                            try
                            {
                                await Texture2DConverter.ConvertToStreamAsync(
                                    texture, bundle, spill, TextureImageFormat.WebP, flip: true, ct).ConfigureAwait(false);
                                spill.Position = 0;
                                return new R2StreamPayload(spill, extractContext.MimeType);
                            }
                            catch
                            {
                                await spill.DisposeAsync().ConfigureAwait(false);
                                throw;
                            }
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();

                    return Results.File(
                        result.Content,
                        result.ContentType,
                        fileDownloadName: fileName,
                        entityTag: new EntityTagHeaderValue($"\"{result.ETag ?? md5}\""));
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Bundle");

            var extractableTypesStr = string.Join(",", ExtractContext.Extensions);
            app.MapGet("/vfs/Bundle/extractable_types",
                    (CancellationToken cancellationToken) => Results.JsonAsFile(
                        ExtractContext.Extensions,
                        "extractable_types.json",
                        $"extractable-{extractableTypesStr}",
                        cancellationToken))
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Bundle");
        }
    }
}
