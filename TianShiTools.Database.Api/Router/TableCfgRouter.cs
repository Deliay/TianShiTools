using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Http;

namespace TianShiTools.Database.Api.Router;

public static class TableCfgRouter
{
    extension(WebApplication app)
    {
        public void RegisterTableCfgRouters()
        {
            var tables = app.Services.GetRequiredService<TableManager>();
            var bootstrapper = app.Services.GetRequiredService<VfsBoostrapService>();
            
            app.MapGet("/table", () => Results.JsonAsFile(tables.TableNames,
                    fileName: "tables.json",
                    etag: $"{bootstrapper.CurrentVersion}-tables"))
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表列表")
                .WithDescription("获取所有可用的数据表名称列表")
                .WithTags("DataTable");

            app.MapGet("/table/{table}", ([FromRoute] string table) =>
                {
                    if (!tables.HasTable(table)) return Results.NotFound();
                    var data = tables.GetTableKeys(table);
                    return Results.JsonAsFile(data,
                        fileName: $"{table}_keys.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表键列表")
                .WithDescription("获取指定数据表的所有键值列表")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/brief", ([FromRoute] string table) =>
                {
                    if (!tables.HasTable(table)) return Results.NotFound();

                    return Results.JsonAsFile(tables.TableBriefItems(table),
                        fileName: $"{table}_brief.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}-brief");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表摘要")
                .WithDescription("获取指定数据表的摘要信息，仅部分表支持，如果返回404则是不支持")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/all", ([FromRoute] string table) =>
                {
                    if (!tables.HasTable(table)) return Results.NotFound();

                    return Results.JsonAsFile(tables.GetTableAllData(table),
                        fileName: $"{table}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}-all");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表完整数据")
                .WithDescription("获取指定数据表的完整数据")
                .WithTags("DataTable");

            app.MapGet("/table/{table}/{key}", ([FromRoute] string table, [FromRoute] string key) =>
                {
                    if (!tables.HasTable(table)) return Results.NotFound();
                    var data = tables.GetTableValue(table, key);
                    return Results.JsonAsFile(data,
                        fileName: $"{table}_{key}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{table}-{key}");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表单条记录")
                .WithDescription("获取指定数据表中指定键的单条记录数据")
                .WithTags("DataTable");

            app.MapGet("/i18n", () => Results.JsonAsFile(
                    tables.I18nTables.TableNames,
                    "i18n.json",
                    $"{bootstrapper.CurrentVersion}-i18n"))
                .WithName("国际化语言列表")
                .WithDescription("获取所有可用的国际化语言列表")
                .WithTags("I18n");
        }
    }
}