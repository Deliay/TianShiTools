using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;
using TianShiTools.Database.Direct.Api.Cdn;
using TianShiTools.Database.Direct.Api.Endfield;

namespace TianShiTools.Database.Direct.Api.Router;

public static class DirectTableRouter
{
    extension(WebApplication app)
    {
        public void RegisterDirectTableRouters()
        {
            var tableService = app.Services.GetRequiredService<DirectTableService>();
            var bootstrapper = app.Services.GetRequiredService<CdnVfsBootstrapService>();
            var versionProvider = app.Services.GetRequiredService<IVersionProvider>();

            app.MapGet("/table", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var tableNames = await tableService.GetAllTableNamesAsync(cancellationToken).ConfigureAwait(false);
                    if (tableNames is null)
                        return Results.NotFound();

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

            app.MapGet("/table/{table}", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table))
                        return Results.NotFound();

                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = versionProvider.CurrentVersion;
                    var result = await tableService.GetTableKeysStreamAsync(version, table, cancellationToken)
                        .ConfigureAwait(false);
                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-{table}";

                    return Results.StreamAsFile(
                        result.Content,
                        fileName: $"{table}_keys.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表键列表")
                .WithDescription("获取指定数据表的所有键值列表（支持按版本S3缓存）")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/brief", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table))
                        return Results.NotFound();

                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = versionProvider.CurrentVersion;
                    var result = await tableService.GetTableBriefStreamAsync(version, table, cancellationToken)
                        .ConfigureAwait(false);
                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-{table}-brief";

                    return Results.StreamAsFile(
                        result.Content,
                        fileName: $"{table}_brief.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表摘要")
                .WithDescription("获取指定数据表的摘要信息，仅部分表支持，如果返回404则是不支持（支持按版本S3缓存）")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/all", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table))
                        return Results.NotFound();

                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = versionProvider.CurrentVersion;
                    var result = await tableService.GetFullTableStreamAsync(version, table, cancellationToken)
                        .ConfigureAwait(false);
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

            app.MapGet("/table/{table}/{key}", async ([FromRoute] string table, [FromRoute] string key, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(key))
                        return Results.NotFound();

                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = versionProvider.CurrentVersion;
                    var result = await tableService.GetTableKeyStreamAsync(version, table, key, cancellationToken)
                        .ConfigureAwait(false);
                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-{table}-{key}";

                    return Results.StreamAsFile(
                        result.Content,
                        fileName: $"{table}_{key}.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表单条记录")
                .WithDescription("获取指定数据表中指定键的单条记录数据（先走完整表缓存策略，再将单条记录缓存到S3）")
                .WithTags("DataTable");
        }
    }
}
