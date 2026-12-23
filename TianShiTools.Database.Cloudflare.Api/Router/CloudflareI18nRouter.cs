using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Streaming;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Cloudflare.Api.Router;

public static class CloudflareI18nRouter
{
    extension(WebApplication app)
    {
        public void RegisterCloudflareI18nRouters()
        {
            var tableService = app.Services.GetRequiredService<CloudflareTableService>();
            var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();

            app.MapGet("/i18n", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var locales = await tableService.GetI18nLocalesAsync(cancellationToken).ConfigureAwait(false);
                    return locales is null
                        ? Results.NotFound()
                        : Results.JsonAsFile(locales, "i18n.json", $"{bootstrapper.CurrentVersion}-i18n", cancellationToken);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("I18n");

            app.MapGet("/i18n/search/{searchTables}/{*criteria}",
                    async ([FromRoute] string criteria, [FromRoute] string searchTables, CancellationToken cancellationToken) =>
                    {
                        try
                        {
                            await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                            var version = bootstrapper.CurrentVersion;
                            var result = await tableService.SearchI18nStreamAsync(version, searchTables, criteria, cancellationToken)
                                .ConfigureAwait(false);
                            if (result is null) return Results.NotFound();

                            return Results.StreamAsFile(
                                result.Content,
                                fileName: null,
                                etag: result.ETag is { Length: > 0 } ? result.ETag : $"{version}-i18n-search",
                                contentType: result.ContentType);
                        }
                        catch (ArgumentException ex)
                        {
                            return Results.BadRequest(ex.Message);
                        }
                    })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("I18n");

            app.MapGet("/i18n/{locale}/{key}", async ([FromRoute] string locale, [FromRoute] string key, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var value = await tableService.GetI18nKeyAsync(version, locale, key, cancellationToken).ConfigureAwait(false);

                    return value is null
                        ? Results.NotFound()
                        : Results.Bytes(
                            Encoding.UTF8.GetBytes(value),
                            contentType: "text/plain; charset=utf-8",
                            entityTag: new EntityTagHeaderValue($"\"{version}-{locale}-{key}\""));
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("I18n");

            app.MapGet("/i18n/dict/{locale}/table/{table}/all",
                    async ([FromRoute] string locale, [FromRoute] string table, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                        if (!await tableService.HasLocaleAsync(locale, cancellationToken).ConfigureAwait(false)
                            || !await tableService.HasTableAsync(table, cancellationToken).ConfigureAwait(false))
                            return Results.NotFound();

                        var version = bootstrapper.CurrentVersion;
                        var result = await tableService.GetTableAllTranslateDictStreamAsync(version, locale, table, cancellationToken)
                            .ConfigureAwait(false);
                        if (result is null) return Results.NotFound();

                        return Results.StreamAsFile(
                            result.Content,
                            $"language-dict-{locale}-{table}.json",
                            etag: result.ETag is { Length: > 0 } ? result.ETag : $"{version}-{locale}-{table}-all",
                            contentType: result.ContentType);
                    })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("I18n");

            app.MapGet("/i18n/dict/{locale}/table/{table}/{key}",
                    async ([FromRoute] string locale, [FromRoute] string table, [FromRoute] string key, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                        if (!await tableService.HasLocaleAsync(locale, cancellationToken).ConfigureAwait(false)
                            || !await tableService.HasTableAsync(table, cancellationToken).ConfigureAwait(false))
                            return Results.NotFound();

                        var version = bootstrapper.CurrentVersion;
                        var result = await tableService.GetTableKeyTranslateDictStreamAsync(version, locale, table, key, cancellationToken)
                            .ConfigureAwait(false);
                        if (result is null) return Results.NotFound();

                        return Results.StreamAsFile(
                            result.Content,
                            $"language-dict-{locale}-{table}_{key}.json",
                            etag: result.ETag is { Length: > 0 } ? result.ETag : $"{version}-{locale}-{table}-{key}",
                            contentType: result.ContentType);
                    })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("I18n");
        }
    }
}
