using System.Text.Json;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;
using TianShiTools.Database.Direct.Api.Cache;
using TianShiTools.Database.Direct.Api.Cdn;

namespace TianShiTools.Database.Direct.Api.Router;

public static class DirectTableRouter
{
    extension(WebApplication app)
    {
        public void RegisterDirectTableRouters()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<CdnVfsBootstrapService>();
            var versionProvider = app.Services.GetRequiredService<IVersionProvider>();
            var s3Cache = app.Services.GetRequiredService<S3CacheService>();

            app.MapGet("/table", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Table, out var tableBlock))
                        return Results.NotFound();

                    var tableNames = tableBlock.Files
                        .Select(static f => Path.GetFileNameWithoutExtension(f))
                        .ToArray();

                    return Results.JsonAsFile(
                        tableNames,
                        fileName: "tables.json",
                        etag: $"{versionProvider.CurrentVersion}-tables",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表列表")
                .WithDescription("获取所有可用的数据表名称列表")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/all", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table))
                        return Results.NotFound();

                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    if (!vfsDir.TryGetValue(EVFSBlockType.Table, out var tableBlock)
                        || !tableBlock.TryGetFile($"Data/TableCfg/{table}.bytes", out var vfsFile))
                        return Results.NotFound();

                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "table",
                        key: $"{table}.json",
                        defaultContentType: "application/json",
                        factory: async ct =>
                        {
                            var utf8Bytes = await tableBlock.ExtractAsSparkBufferUtf8Async(vfsFile, default(JsonWriterOptions), ct)
                                .ConfigureAwait(false);
                            return new S3CachePayload(utf8Bytes, "application/json");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-{table}-all";

                    return Results.StreamAsFile(
                        result.Content,
                        fileName: $"{table}.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表完整数据")
                .WithDescription("从CDN直接解包指定数据表的完整UTF-8 JSON数据（支持按版本S3缓存）")
                .WithTags("DataTable");
        }
    }
}
