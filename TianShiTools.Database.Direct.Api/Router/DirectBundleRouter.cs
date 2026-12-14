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

public static class DirectBundleRouter
{
    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream ms)
        {
            if (ms.Position == 0 && ms.TryGetBuffer(out var seg) && seg.Offset == 0 && seg.Array is not null && seg.Count == seg.Array.Length)
                return seg.Array;

            return ms.ToArray();
        }

        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
        return copy.ToArray();
    }

    extension(WebApplication app)
    {
        public void RegisterDirectBundleRouters()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<CdnVfsBootstrapService>();
            var versionProvider = app.Services.GetRequiredService<IVersionProvider>();
            var s3Cache = app.Services.GetRequiredService<S3CacheService>();

            app.MapGet("/vfs/Bundle/tree/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureBundleManifestReadyAsync(cancellationToken).ConfigureAwait(false);
                    return vfsDir.Manifest is not { } manifest
                        ? Results.NotFound()
                        : Results.JsonAsFile(
                            manifest.GetFolders(folder ?? ""),
                            fileName: $"vfs_tree_{(folder ?? "").Replace('/', '_')}.json",
                            etag: $"{versionProvider.CurrentVersion}-tree-{folder}",
                            cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Bundle目录树")
                .WithDescription("获取指定目录下的Bundle文件夹结构")
                .WithTags("Bundle");

            app.MapGet("/vfs/Bundle/files/{*folder}", async ([FromRoute] string? folder, CancellationToken cancellationToken) =>
                {
                    if (folder is not { Length: > 0 })
                        return Results.NotFound();

                    await bootstrapper.EnsureBundleManifestReadyAsync(cancellationToken).ConfigureAwait(false);
                    return vfsDir.Manifest is not { } manifest
                        ? Results.NotFound()
                        : Results.JsonAsFile(
                            manifest.GetFiles(folder),
                            fileName: $"vfs_files_{folder.Replace('/', '_')}.json",
                            etag: $"{versionProvider.CurrentVersion}-files-{folder}",
                            cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("Bundle文件列表")
                .WithDescription("获取指定目录下的所有Bundle文件列表")
                .WithTags("Bundle");

            app.MapGet("/vfs/Bundle/file/{*file}", async ([FromRoute] string? file, CancellationToken cancellationToken) =>
                {
                    if (file is not { Length: > 0 })
                        return Results.NotFound();

                    await bootstrapper.EnsureBundleReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (vfsDir.Manifest is not { } manifest
                        || !manifest.TryGetAssetInfo(file, out var assetInfo)
                        || !ExtractContext.TryGetValue(assetInfo.Path.AsSpan(), out var extractContext)
                        || !manifest.TryGetFileBundleInfo(assetInfo, out var bundleFile)
                        || !vfsDir.TryGetValue(EVFSBlockType.Bundle, out var bundleBlock)
                        || !bundleBlock.TryGetFile($"Data/Bundles/Windows/{bundleFile.Name}", out var bundleFileInfo))
                        return Results.NotFound();

                    var version = versionProvider.CurrentVersion;
                    var md5 = bundleFileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var fileName = Path.ChangeExtension(Path.GetFileName(assetInfo.Path), extractContext.Ext);
                    var mimeType = extractContext.MimeType;
                    var cacheKey = Path.ChangeExtension(assetInfo.Path.Replace('\\', '/').TrimStart('/'), extractContext.Ext);

                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "bundle",
                        key: cacheKey,
                        defaultContentType: mimeType,
                        factory: async ct =>
                        {
                            await using var extractedStream = await bundleFileInfo.ExtractAsync(bundleBlock, assetInfo, ct)
                                .ConfigureAwait(false);
                            var bytes = await ReadAllBytesAsync(extractedStream, ct).ConfigureAwait(false);
                            return new S3CachePayload(bytes, mimeType);
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etagValue = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-{assetInfo.Path}-{md5}";

                    return Results.File(
                        result.Content,
                        result.ContentType,
                        fileDownloadName: fileName,
                        entityTag: new EntityTagHeaderValue($"\"{etagValue}\""));
                })
                .CacheOutput(cfg => cfg.Expire(TimeSpan.FromDays(7)))
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("Bundle文件提取")
                .WithDescription("从CDN Bundle中直接提取指定的单个文件（支持按版本S3缓存）")
                .WithTags("Bundle");

            var extractableTypesStr = string.Join(",", ExtractContext.Extensions);
            app.MapGet("/vfs/Bundle/extractable_types",
                    (CancellationToken cancellationToken) => Results.JsonAsFile(
                        ExtractContext.Extensions,
                        "extractable_types.json",
                        $"{versionProvider.CurrentVersion}-{extractableTypesStr}",
                        cancellationToken))
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("可提取文件类型")
                .WithDescription("获取所有支持提取的文件类型列表")
                .WithTags("Bundle");
        }
    }
}
