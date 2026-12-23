using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Streaming;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Cloudflare.Api.Router;

public static class CloudflareTableRouter
{
    extension(WebApplication app)
    {
        public void RegisterCloudflareTableRouters()
        {
            var tableService = app.Services.GetRequiredService<CloudflareTableService>();
            var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();

            app.MapGet("/table", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                    var names = await tableService.GetAllTableNamesAsync(cancellationToken).ConfigureAwait(false);
                    return names is null
                        ? Results.NotFound()
                        : Results.JsonAsFile(names, "tables.json", $"{bootstrapper.CurrentVersion}-tables", cancellationToken);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("DataTable");

            app.MapGet("/table/{table}", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table)) return Results.NotFound();
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);

                    var version = bootstrapper.CurrentVersion;
                    if (!await tableService.IsTablesReadyAsync(version, cancellationToken).ConfigureAwait(false))
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

                    var result = await tableService.GetTableKeysStreamAsync(version, table, cancellationToken).ConfigureAwait(false);
                    if (result is null) return Results.NotFound();

                    return Results.StreamAsFile(
                        result.Content,
                        $"{table}_keys.json",
                        etag: result.ETag is { Length: > 0 } ? result.ETag : $"{version}-{table}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("DataTable");

            app.MapGet("/table/{table}/brief", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table)) return Results.NotFound();
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);

                    var version = bootstrapper.CurrentVersion;
                    if (!await tableService.IsTablesReadyAsync(version, cancellationToken).ConfigureAwait(false))
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

                    var result = await tableService.GetTableBriefStreamAsync(version, table, cancellationToken).ConfigureAwait(false);
                    if (result is null) return Results.NotFound();

                    return Results.StreamAsFile(
                        result.Content,
                        $"{table}_brief.json",
                        etag: result.ETag is { Length: > 0 } ? result.ETag : $"{version}-{table}-brief",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("DataTable");

            app.MapGet("/table/{table}/all", async ([FromRoute] string table, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table)) return Results.NotFound();
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);

                    var version = bootstrapper.CurrentVersion;
                    if (!await tableService.IsTablesReadyAsync(version, cancellationToken).ConfigureAwait(false))
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

                    var result = await tableService.GetFullTableStreamAsync(version, table, cancellationToken).ConfigureAwait(false);
                    if (result is null) return Results.NotFound();

                    return Results.StreamAsFile(
                        result.Content,
                        $"{table}.json",
                        etag: result.ETag is { Length: > 0 } ? result.ETag : $"{version}-{table}-all",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("DataTable");

            app.MapGet("/table/{table}/{key}", async ([FromRoute] string table, [FromRoute] string key, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(key)) return Results.NotFound();
                    await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);

                    var version = bootstrapper.CurrentVersion;
                    if (!await tableService.IsTablesReadyAsync(version, cancellationToken).ConfigureAwait(false))
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

                    var result = await tableService.GetTableKeyStreamAsync(version, table, key, cancellationToken).ConfigureAwait(false);
                    if (result is null) return Results.NotFound();

                    return Results.StreamAsFile(
                        result.Content,
                        $"{table}_{key}.json",
                        etag: result.ETag is { Length: > 0 } ? result.ETag : $"{version}-{table}-{key}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("DataTable");
        }
    }
}
