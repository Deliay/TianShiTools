using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;
using TianShiTools.Database.Direct.Api.Cdn;
using TianShiTools.Database.Direct.Api.Endfield;

namespace TianShiTools.Database.Direct.Api.Router;

public static class DirectI18nRouter
{
    extension(WebApplication app)
    {
        public void RegisterDirectI18nRouters()
        {
            var tableService = app.Services.GetRequiredService<DirectTableService>();
            var bootstrapper = app.Services.GetRequiredService<CdnVfsBootstrapService>();
            var versionProvider = app.Services.GetRequiredService<IVersionProvider>();

            app.MapGet("/i18n", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var locales = await tableService.GetI18nLocalesAsync(cancellationToken).ConfigureAwait(false);
                    if (locales is null)
                        return Results.NotFound();

                    return Results.JsonAsFile(
                        locales,
                        fileName: "i18n.json",
                        etag: $"{versionProvider.CurrentVersion}-i18n",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("国际化语言列表")
                .WithDescription("获取所有可用的国际化语言列表")
                .WithTags("I18n");

            app.MapGet("/i18n/search/{searchTables}/{*criteria}",
                    async ([FromRoute] string criteria, [FromRoute] string searchTables, CancellationToken cancellationToken) =>
                    {
                        try
                        {
                            await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                            var version = versionProvider.CurrentVersion;
                            var result = await tableService.SearchI18nStreamAsync(version, searchTables, criteria, cancellationToken)
                                .ConfigureAwait(false);
                            if (result is null)
                                return Results.NotFound();

                            var etag = result.ETag is { Length: > 0 }
                                ? result.ETag
                                : $"{version}-i18n-search-{Convert.ToBase64String(Encoding.UTF8.GetBytes(criteria))}-{Convert.ToBase64String(Encoding.UTF8.GetBytes(searchTables))}";

                            return Results.StreamAsFile(
                                result.Content,
                                fileName: null,
                                etag: etag,
                                contentType: result.ContentType);
                        }
                        catch (ArgumentException ex)
                        {
                            return Results.BadRequest(ex.Message);
                        }
                    })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("国际化文本搜索")
                .WithDescription("在指定的国际化表中搜索文本内容（读取缓存的完整表在内存中搜索，并缓存搜索结果到S3）")
                .WithTags("I18n");

            app.MapGet("/i18n/{locale}/{key}", async ([FromRoute] string locale, [FromRoute] string key, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = versionProvider.CurrentVersion;
                    var value = await tableService.GetI18nKeyAsync(version, locale, key, cancellationToken)
                        .ConfigureAwait(false);

                    return value is null
                        ? Results.NotFound()
                        : Results.Bytes(
                            Encoding.UTF8.GetBytes(value),
                            contentType: "text/plain; charset=utf-8",
                            entityTag: new EntityTagHeaderValue($"\"{version}-{locale}-{key}\""));
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("国际化文本查询")
                .WithDescription("根据语言和键值获取对应的国际化文本（读取完整语言表并在内存中缓存单条字段内容）")
                .WithTags("I18n");

            app.MapGet("/i18n/dict/{locale}/table/{table}/all",
                    async ([FromRoute] string locale, [FromRoute] string table, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                        if (!await tableService.HasLocaleAsync(locale, cancellationToken).ConfigureAwait(false)
                            || !await tableService.HasTableAsync(table, cancellationToken).ConfigureAwait(false))
                            return Results.NotFound();

                        var version = versionProvider.CurrentVersion;
                        var result = await tableService.GetTableAllTranslateDictStreamAsync(version, locale, table, cancellationToken)
                            .ConfigureAwait(false);
                        if (result is null)
                            return Results.NotFound();

                        var etag = result.ETag is { Length: > 0 }
                            ? result.ETag
                            : $"{version}-{locale}-{table}-all";

                        return Results.StreamAsFile(
                            result.Content,
                            fileName: $"language-dict-{locale}-{table}.json",
                            etag: etag,
                            contentType: result.ContentType);
                    })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("某数据表完整数据所有语言字典")
                .WithDescription("获取指定数据表的完整数据的语言字典（支持按版本S3缓存）")
                .WithTags("I18n");

            app.MapGet("/i18n/dict/{locale}/table/{table}/{key}",
                    async ([FromRoute] string locale, [FromRoute] string table, [FromRoute] string key, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                        if (!await tableService.HasLocaleAsync(locale, cancellationToken).ConfigureAwait(false)
                            || !await tableService.HasTableAsync(table, cancellationToken).ConfigureAwait(false))
                            return Results.NotFound();

                        var version = versionProvider.CurrentVersion;
                        var result = await tableService.GetTableKeyTranslateDictStreamAsync(version, locale, table, key, cancellationToken)
                            .ConfigureAwait(false);
                        if (result is null)
                            return Results.NotFound();

                        var etag = result.ETag is { Length: > 0 }
                            ? result.ETag
                            : $"{version}-{locale}-{table}-{key}";

                        return Results.StreamAsFile(
                            result.Content,
                            fileName: $"language-dict-{locale}-{table}_{key}.json",
                            etag: etag,
                            contentType: result.ContentType);
                    })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("数据表单条记录的语言字典")
                .WithDescription("获取数据表中指定键的单条记录数据的语言字典（支持按版本S3缓存）")
                .WithTags("I18n");
        }
    }
}
