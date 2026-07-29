using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Http;

namespace TianShiTools.Database.Api.Router;

public static class I18nRouter
{
    extension(WebApplication app)
    {
        public void RegisterI18nRouter()
        {
            var tables = app.Services.GetRequiredService<TableManager>();
            var bootstrapper = app.Services.GetRequiredService<VfsBoostrapService>();

            app.MapGet("/i18n/search/{searchTables}/{*criteria}",
                    ([FromRoute] string criteria, [FromRoute] string searchTables) =>
                    {
                        try
                        {
                            var tableSet = searchTables == "all" ? null : new HashSet<string>(searchTables.Split(','));
                            var tablesStr =
                                Convert.ToBase64String(
                                    Encoding.UTF8.GetBytes(JsonSerializer.Serialize(tableSet ?? [])));
                            var etag =
                                $"{bootstrapper.CurrentVersion}-i18n-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(criteria))}-{tablesStr}";
                            var searchService = app.Services.GetRequiredService<I18nSearchService>();
                            var results = searchService.Search(criteria, tableSet);
                            return Results.JsonAsFile(results,
                                fileName: null,
                                etag: etag);
                        }
                        catch (ArgumentException ex)
                        {
                            return Results.BadRequest(ex.Message);
                        }
                    }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("国际化文本搜索")
                .WithDescription("在指定的国际化表中搜索文本内容")
                .WithTags("I18n");

            app.MapGet("/i18n/{locale}/{key}", ([FromRoute] string locale, [FromRoute] string key) =>
                {
                    if (!tables.I18nTables.HasTable(locale)) return Results.NotFound();
                    var data = tables.I18nTables.GetTableValue(locale, key);
                    return data is null
                        ? Results.NotFound()
                        : Results.File(Encoding.UTF8.GetBytes($"{data}"),
                            contentType: "text/plain",
                            entityTag: new EntityTagHeaderValue($"\"{bootstrapper.CurrentVersion}-{locale}-{key}\""));
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("国际化文本查询")
                .WithDescription("根据语言和键值获取对应的国际化文本")
                .WithTags("I18n");


            app.MapGet("/i18n/dict/{locale}/table/{table}/all", ([FromRoute] string locale, [FromRoute] string table) =>
                {
                    if (!tables.HasTable(table)) return Results.NotFound();

                    return Results.JsonAsFile(tables.GetTableAllTranslateDict(locale, table),
                        fileName: $"language-dict-{locale}-{table}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{locale}-{table}-all");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("某数据表完整数据所有语言字典")
                .WithDescription("获取指定数据表的完整数据的语言字典")
                .WithTags("I18n");

            app.MapGet("/i18n/dict/{locale}/table/{table}/{key}",
                    ([FromRoute] string locale, [FromRoute] string table, [FromRoute] string key) =>
                    {
                        if (!tables.I18nTables.HasTable(locale)
                            || !tables.HasTable(table)) return Results.NotFound();
                        var data = tables.GetTableKeyTranslateDict(locale, table, key);
                        return Results.JsonAsFile(data,
                            fileName: $"language-dict-{locale}-{table}_{key}.json",
                            etag: $"{bootstrapper.CurrentVersion}-{locale}-{table}-{key}");
                    }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表单条记录的语言字典")
                .WithDescription("获取数据表中指定键的单条记录数据的语言字典")
                .WithTags("I18n");
        }
    }
}