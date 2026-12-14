using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Api.Router;

public static class TableCfgRouter
{
    extension(WebApplication app)
    {
        public void RegisterTableCfgRouters()
        {
            var tables = app.Services.GetRequiredService<TableManager>();
            var bootstrapper = app.Services.GetRequiredService<IVersionProvider>();
            
            app.MapGet("/table", (CancellationToken cancellationToken) => Results.JsonAsFile(tables.TableNames,
                    fileName: "tables.json",
                    etag: $"{bootstrapper.CurrentVersion}-tables",
                    cancellationToken: cancellationToken))
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表列表")
                .WithDescription("获取所有可用的数据表名称列表")
                .WithTags("DataTable");

            app.MapGet("/table/{table}", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    var generic = await tables.TryGetGenericTableAsync(table, cancellationToken);
                    if (generic is null) return Results.NotFound();
                    return Results.JsonAsFile(generic.Keys,
                        fileName: $"{table}_keys.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}",
                        cancellationToken: cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表键列表")
                .WithDescription("获取指定数据表的所有键值列表")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/brief", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    var brief = await tables.TryGetTableBriefItemsAsync(table, cancellationToken);
                    if (brief is null) return Results.NotFound();

                    return Results.JsonAsFile(brief,
                        fileName: $"{table}_brief.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}-brief",
                        cancellationToken: cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表摘要")
                .WithDescription("获取指定数据表的摘要信息，仅部分表支持，如果返回404则是不支持")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/all", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    var generic = await tables.TryGetGenericTableAsync(table, cancellationToken);
                    if (generic is null) return Results.NotFound();

                    return Results.JsonAsFile(generic,
                        fileName: $"{table}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}-all",
                        cancellationToken: cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表完整数据")
                .WithDescription("获取指定数据表的完整数据")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/{key}", async ([FromRoute] string table, [FromRoute] string key, CancellationToken cancellationToken) =>
                {
                    var generic = await tables.TryGetGenericTableAsync(table, cancellationToken);
                    if (generic is null) return Results.NotFound();
                    var data = generic.GetTableValue(key);
                    return Results.JsonAsFile(data,
                        fileName: $"{table}_{key}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}-{key}",
                        cancellationToken: cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表单条记录")
                .WithDescription("获取指定数据表中指定键的单条记录数据")
                .WithTags("DataTable");

            app.MapGet("/i18n", (CancellationToken cancellationToken) => Results.JsonAsFile(
                    tables.I18nTables.TableNames,
                    "i18n.json",
                    $"{bootstrapper.CurrentVersion}-i18n",
                    cancellationToken))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("国际化语言列表")
                .WithDescription("获取所有可用的国际化语言列表")
                .WithTags("I18n");
        }
    }
}