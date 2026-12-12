using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Api.Router;

public static class I18nRouter
{
    extension(WebApplication app)
    {
        public void RegisterI18nRouter()
        {
            var tables = app.Services.GetRequiredService<TableManager>();
            var bootstrapper = app.Services.GetRequiredService<IVersionProvider>();
            var searchService = app.Services.GetRequiredService<I18nSearchService>();

            app.MapGet("/i18n/search/{searchTables}/{*criteria}",
                    async ([FromRoute] string criteria, [FromRoute] string searchTables, CancellationToken cancellationToken) =>
                    {
                        try
                        {
                            var tableSet = searchTables == "all" ? null : new HashSet<string>(searchTables.Split(','));
                            var etag =
                                $"{bootstrapper.CurrentVersion}-i18n-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(criteria))}-{Convert.ToBase64String(Encoding.UTF8.GetBytes(searchTables))}";
                            var results = await searchService.SearchAsync(criteria, tableSet, cancellationToken);
                            return Results.JsonAsFile(results,
                                fileName: null,
                                etag: etag,
                                cancellationToken: cancellationToken);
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
                    var data = tables.I18nTables.GetTableValue(locale, key);
                    return data is null
                        ? Results.NotFound()
                        : Results.Bytes(Encoding.UTF8.GetBytes(data.ToString()!),
                            contentType: "text/plain; charset=utf-8",
                            entityTag: new EntityTagHeaderValue($"\"{bootstrapper.CurrentVersion}-{locale}-{key}\""));
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("国际化文本查询")
                .WithDescription("根据语言和键值获取对应的国际化文本")
                .WithTags("I18n");


            app.MapGet("/i18n/dict/{locale}/table/{table}/all", async ([FromRoute] string locale, [FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (!tables.HasTable(table)) return Results.NotFound();

                    var dict = await tables.GetTableAllTranslateDictAsync(locale, table, cancellationToken);
                    return Results.JsonAsFile(dict,
                        fileName: $"language-dict-{locale}-{table}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{locale}-{table}-all",
                        cancellationToken: cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("某数据表完整数据所有语言字典")
                .WithDescription("获取指定数据表的完整数据的语言字典")
                .WithTags("I18n");

            app.MapGet("/i18n/dict/{locale}/table/{table}/{key}",
                    async ([FromRoute] string locale, [FromRoute] string table, [FromRoute] string key, CancellationToken cancellationToken) =>
                    {
                        if (!tables.I18nTables.HasTable(locale)
                            || !tables.HasTable(table)) return Results.NotFound();
                        var data = await tables.GetTableKeyTranslateDictAsync(locale, table, key, cancellationToken);
                        return Results.JsonAsFile(data,
                            fileName: $"language-dict-{locale}-{table}_{key}.json",
                            etag: $"{bootstrapper.CurrentVersion}-{locale}-{table}-{key}",
                            cancellationToken: cancellationToken);
                    }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表单条记录的语言字典")
                .WithDescription("获取数据表中指定键的单条记录数据的语言字典")
                .WithTags("I18n");
        }
    }
}