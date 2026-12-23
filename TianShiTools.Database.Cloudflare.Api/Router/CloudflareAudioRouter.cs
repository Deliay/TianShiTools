using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Endfield;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Cloudflare.Api.Router;

public static class CloudflareAudioRouter
{
    extension(WebApplication app)
    {
        public void RegisterCloudflareAudioRouters()
        {
            var audioManager = app.Services.GetRequiredService<CloudflareAudioManager>();
            var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();
            var r2 = app.Services.GetRequiredService<R2StorageService>();

            app.MapGet("/audios/dialogs", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var languages = await audioManager.GetLanguagesAsync(version, cancellationToken).ConfigureAwait(false);
                    return Results.JsonAsFile(languages, "audio-languages.json", $"{version}-audio-languages", cancellationToken);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/files", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var key = r2.BuildVersionedKey(version, "audio", "dialogs/files.json");
                    var cached = await r2.TryGetStreamAsync(key, "application/json", cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    if (cached is null) return Results.NotFound();

                    return Results.StreamAsFile(
                        cached.Content,
                        "audio-dialog-files.json",
                        etag: cached.ETag ?? $"{version}-audio-dialog-files",
                        contentType: cached.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");

            // Cross-version shared track for decoded MP3 audio
            app.MapGet("/audios/dialogs/file/{language}/{*path}", async ([FromRoute] string language, [FromRoute] string path, CancellationToken cancellationToken) =>
                {
                    var normalizedPath = path.Replace('\\', '/').TrimStart('/');
                    var sharedKey = r2.BuildSharedKey("audio", $"dialogs/file/{language}/{normalizedPath}.mp3");
                    var result = await r2.GetOrCreateStreamAsync(
                        sharedKey,
                        "audio/mp3",
                        async ct =>
                        {
                            await bootstrapper.EnsureInitializedAsync(ct).ConfigureAwait(false);
                            var mp3 = await audioManager.TryExtractAudioFileAsync(bootstrapper.CurrentVersion, language, path, null, ct)
                                .ConfigureAwait(false);
                            return mp3 is null ? null : new R2StreamPayload(mp3, "audio/mp3");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    var fileName = Path.GetFileName(path);
                    return Results.StreamAsFile(
                        result.Content,
                        $"{language}-{fileName}.mp3",
                        etag: result.ETag ?? $"audio-{language}-{fileName}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Audio");

            app.MapMethods("/audios/dialogs/vo/{language}/{*voId}", [HttpMethods.Head],
                    async ([FromRoute] string language, [FromRoute] string voId, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                        return await audioManager.HasAudioByVoiceIdAsync(bootstrapper.CurrentVersion, language, voId, cancellationToken)
                            .ConfigureAwait(false)
                            ? Results.Ok()
                            : Results.NotFound();
                    })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/vo/{language}/{*voId}", async ([FromRoute] string language, [FromRoute] string voId, CancellationToken cancellationToken) =>
                {
                    var normalizedVoId = voId.Replace('\\', '/').TrimStart('/');
                    var sharedKey = r2.BuildSharedKey("audio", $"dialogs/vo/{language}/{normalizedVoId}.mp3");
                    var result = await r2.GetOrCreateStreamAsync(
                        sharedKey,
                        "audio/mp3",
                        async ct =>
                        {
                            await bootstrapper.EnsureInitializedAsync(ct).ConfigureAwait(false);
                            var mp3 = await audioManager.TryExtractAudioByVoiceIdAsync(bootstrapper.CurrentVersion, language, voId, ct)
                                .ConfigureAwait(false);
                            return mp3 is null ? null : new R2StreamPayload(mp3, "audio/mp3");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    var fileName = Path.GetFileName(voId);
                    return Results.StreamAsFile(
                        result.Content,
                        $"{language}-{fileName}.mp3",
                        etag: result.ETag ?? $"vo-{language}-{fileName}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/music/spaceship", async ([FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var version = bootstrapper.CurrentVersion;
                    var key = r2.BuildVersionedKey(version, "audio", $"music/spaceship-list-{normalizedLocale}.json");

                    var result = await r2.GetOrCreateStreamAsync(
                        key,
                        "application/json",
                        async ct =>
                        {
                            var list = await audioManager.GetSpaceshipMusicListAsync(version, normalizedLocale, ct).ConfigureAwait(false);
                            var spill = r2.CreateSpillStream("tianshi-spaceship-");
                            await JsonSerializer.SerializeAsync(spill, list, cancellationToken: ct).ConfigureAwait(false);
                            spill.Position = 0;
                            return new R2StreamPayload(spill, "application/json");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"spaceship-music-{normalizedLocale}.json",
                        etag: result.ETag ?? $"{version}-spaceship-{normalizedLocale}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");

            app.MapMethods("/audios/music/spaceship/{*itemId}", [HttpMethods.Head],
                    async ([FromRoute] string itemId, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                        var wemId = await audioManager.ResolveSpaceshipMusicWemIdAsync(bootstrapper.CurrentVersion, itemId, cancellationToken)
                            .ConfigureAwait(false);
                        return wemId.HasValue ? Results.Ok() : Results.NotFound();
                    })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/music/spaceship/{*itemId}", async ([FromRoute] string itemId, CancellationToken cancellationToken) =>
                {
                    var fileName = Path.GetFileName(itemId);
                    var sharedKey = r2.BuildSharedKey("audio", $"music/spaceship/{fileName}.mp3");
                    var result = await r2.GetOrCreateStreamAsync(
                        sharedKey,
                        "audio/mp3",
                        async ct =>
                        {
                            await bootstrapper.EnsureInitializedAsync(ct).ConfigureAwait(false);
                            var version = bootstrapper.CurrentVersion;
                            var wemId = await audioManager.ResolveSpaceshipMusicWemIdAsync(version, itemId, ct).ConfigureAwait(false);
                            if (wemId is null) return null;

                            // Reuse shared/audio/wem/{wemId}.mp3 if already decoded to avoid duplicate transcoding
                            var wemSharedKey = r2.BuildSharedKey("audio", $"wem/{wemId.Value}.mp3");
                            var existingWem = await r2.TryGetStreamAsync(wemSharedKey, "audio/mp3", cancellationToken: ct).ConfigureAwait(false);
                            if (existingWem is not null)
                            {
                                var spill = r2.CreateSpillStream("tianshi-sfx-");
                                await using (existingWem.Content.ConfigureAwait(false))
                                    await existingWem.Content.CopyToAsync(spill, 64 * 1024, ct).ConfigureAwait(false);
                                spill.Position = 0;
                                return new R2StreamPayload(spill, "audio/mp3");
                            }

                            var mp3 = await audioManager.TryGetWemToMp3StreamAsync(version, wemId.Value, ct).ConfigureAwait(false);
                            return mp3 is null ? null : new R2StreamPayload(mp3, "audio/mp3");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"sfx-{fileName}.mp3",
                        etag: result.ETag ?? $"sfx-{fileName}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/music/maps", async ([FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var version = bootstrapper.CurrentVersion;
                    var key = r2.BuildVersionedKey(version, "audio", $"music/maps-list-{normalizedLocale}.json");

                    var result = await r2.GetOrCreateStreamAsync(
                        key,
                        "application/json",
                        async ct =>
                        {
                            var list = await audioManager.GetMapBgmSummariesAsync(version, normalizedLocale, ct).ConfigureAwait(false);
                            var spill = r2.CreateSpillStream("tianshi-maps-");
                            await JsonSerializer.SerializeAsync(spill, list, cancellationToken: ct).ConfigureAwait(false);
                            spill.Position = 0;
                            return new R2StreamPayload(spill, "application/json");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"map-bgm-list-{normalizedLocale}.json",
                        etag: result.ETag ?? $"{version}-map-bgm-list-{normalizedLocale}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/music/maps/{levelId}", async ([FromRoute] string levelId, [FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var version = bootstrapper.CurrentVersion;
                    var key = r2.BuildVersionedKey(version, "audio", $"music/maps/{levelId}-{normalizedLocale}.json");

                    var result = await r2.GetOrCreateStreamAsync(
                        key,
                        "application/json",
                        async ct =>
                        {
                            var detail = await audioManager.GetMapBgmDetailAsync(version, levelId, normalizedLocale, ct).ConfigureAwait(false);
                            if (detail is null) return null;
                            var spill = r2.CreateSpillStream("tianshi-map-");
                            await JsonSerializer.SerializeAsync(spill, detail, cancellationToken: ct).ConfigureAwait(false);
                            spill.Position = 0;
                            return new R2StreamPayload(spill, "application/json");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"map-bgm-{levelId}-{normalizedLocale}.json",
                        etag: result.ETag ?? $"{version}-map-bgm-{levelId}-{normalizedLocale}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/pck/wem/{hash}/mp3", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    var sharedKey = r2.BuildSharedKey("audio", $"wem/{hash}.mp3");
                    var result = await r2.GetOrCreateStreamAsync(
                        sharedKey,
                        "audio/mp3",
                        async ct =>
                        {
                            await bootstrapper.EnsureInitializedAsync(ct).ConfigureAwait(false);
                            var mp3 = await audioManager.TryGetWemToMp3StreamAsync(bootstrapper.CurrentVersion, hash, ct)
                                .ConfigureAwait(false);
                            return mp3 is null ? null : new R2StreamPayload(mp3, "audio/mp3");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"wem-{hash}.mp3",
                        etag: result.ETag ?? $"wem-{hash}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/chunks", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var key = r2.BuildVersionedKey(version, "audio", $"bnk/{hash}.chunks.json");
                    var result = await r2.GetOrCreateStreamAsync(
                        key,
                        "application/json",
                        async ct =>
                        {
                            var chunks = await audioManager.TryGetBankChunksAsync(version, hash, ct).ConfigureAwait(false);
                            if (chunks is null) return null;
                            var spill = r2.CreateSpillStream("tianshi-bnk-chunks-");
                            await JsonSerializer.SerializeAsync(spill, chunks, cancellationToken: ct).ConfigureAwait(false);
                            spill.Position = 0;
                            return new R2StreamPayload(spill, "application/json");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"bank-chunks-{hash}.json",
                        etag: result.ETag ?? $"{version}-chunks-bnk-{hash}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/tree", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var key = r2.BuildVersionedKey(version, "audio", $"bnk/{hash}.tree.json");
                    var result = await r2.GetOrCreateStreamAsync(
                        key,
                        "application/json",
                        async ct =>
                        {
                            var tree = await audioManager.FindHashAsync(version, hash, [], ct).ConfigureAwait(false);
                            var spill = r2.CreateSpillStream("tianshi-bnk-tree-");
                            await JsonSerializer.SerializeAsync(spill, tree, cancellationToken: ct).ConfigureAwait(false);
                            spill.Position = 0;
                            return new R2StreamPayload(spill, "application/json");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"search-bnk-{hash}.json",
                        etag: result.ETag ?? $"{version}-tree-bnk-{hash}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/raw", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    var key = r2.BuildVersionedKey(version, "audio", $"bnk/{hash}.bnk");
                    var result = await r2.GetOrCreateStreamAsync(
                        key,
                        "application/octet-stream",
                        async ct =>
                        {
                            var raw = await audioManager.TryExtractRawBankStreamAsync(version, hash, ct).ConfigureAwait(false);
                            return raw is null ? null : new R2StreamPayload(raw, "application/octet-stream");
                        },
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (result is null) return Results.NotFound();
                    return Results.StreamAsFile(
                        result.Content,
                        $"{hash}.bnk",
                        etag: result.ETag ?? $"{version}-raw-bnk-{hash}",
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithTags("Audio");
        }
    }
}
