using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;
using TianShiTools.Database.Direct.Api.Cache;
using TianShiTools.Database.Direct.Api.Cdn;
using TianShiTools.Database.Direct.Api.Endfield;

namespace TianShiTools.Database.Direct.Api.Router;

public static class DirectAudioRouter
{
    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream ms)
        {
            if (ms.Position == 0 && ms.TryGetBuffer(out var seg) && seg.Offset == 0 && seg.Array is not null && seg.Count == seg.Array.Length)
                return seg.Array;

            return ms.ToArray();
        }

        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
        return copy.ToArray();
    }

    extension(WebApplication app)
    {
        public void RegisterDirectAudioRouters()
        {
            var audioManager = app.Services.GetRequiredService<DirectAudioManager>();
            var bootstrapper = app.Services.GetRequiredService<CdnVfsBootstrapService>();
            var versionProvider = app.Services.GetRequiredService<IVersionProvider>();
            var s3Cache = app.Services.GetRequiredService<S3CacheService>();

            app.MapGet("/audios/dialogs", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureAudioReadyAsync(cancellationToken).ConfigureAwait(false);
                    var version = versionProvider.CurrentVersion;
                    return Results.JsonAsFile(
                        audioManager.Languages,
                        "audio-languages.json",
                        $"{version}-audio-languages",
                        cancellationToken);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("当前支持的对话音频语言列表")
                .WithDescription("列出当前支持的音频语言列表")
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/files", async (CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: "dialogs/files.json",
                        defaultContentType: "application/json",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureTableReadyAsync(ct).ConfigureAwait(false);
                            var files = await audioManager.GetAudioDialogFilesAsync(ct).ConfigureAwait(false);
                            var bytes = JsonSerializer.SerializeToUtf8Bytes(files);
                            return new S3CachePayload(bytes, "application/json");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-audio-dialog-files.json";

                    return Results.StreamAsFile(
                        result.Content,
                        "audio-dialog-files.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("对话音频列表")
                .WithDescription("对话音频列表（支持按版本S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/file/{language}/{*path}", async ([FromRoute] string language, [FromRoute] string path, CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var normalizedPath = path.Replace('\\', '/').TrimStart('/');
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"dialogs/file/{language}/{normalizedPath}.mp3",
                        defaultContentType: "audio/mp3",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await using var mp3 = await audioManager.TryExtractAudioFileAsync(language, path, null, ct)
                                .ConfigureAwait(false);
                            if (mp3 is null) return null;
                            var bytes = await ReadAllBytesAsync(mp3, ct).ConfigureAwait(false);
                            return new S3CachePayload(bytes, "audio/mp3");
                        },
                        cancellationToken: cancellationToken,
                        track: S3CacheTrack.Shared);

                    if (result is null)
                        return Results.NotFound();

                    var fileName = Path.GetFileName(path);
                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"audio-{language}-{fileName}.mp3";

                    return Results.StreamAsFile(
                        result.Content,
                        $"{language}-{fileName}.mp3",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("某个语言的对话文件")
                .WithDescription("某个语言的对话文件（支持跨版本长期S3缓存）")
                .WithTags("Audio");

            app.MapMethods("/audios/dialogs/vo/{language}/{*voId}", [HttpMethods.Head],
                    async ([FromRoute] string language, [FromRoute] string voId, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureAudioReadyAsync(cancellationToken).ConfigureAwait(false);
                        await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                        return await audioManager.HasAudioByVoiceIdAsync(language, voId, cancellationToken).ConfigureAwait(false)
                            ? Results.Ok()
                            : Results.NotFound();
                    })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes);

            app.MapGet("/audios/dialogs/vo/{language}/{*voId}", async ([FromRoute] string language, [FromRoute] string voId, CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var normalizedVoId = voId.Replace('\\', '/').TrimStart('/');
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"dialogs/vo/{language}/{normalizedVoId}.mp3",
                        defaultContentType: "audio/mp3",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await bootstrapper.EnsureTableReadyAsync(ct).ConfigureAwait(false);
                            await using var mp3 = await audioManager.TryExtractAudioByVoiceIdAsync(language, voId, ct)
                                .ConfigureAwait(false);
                            if (mp3 is null) return null;
                            var bytes = await ReadAllBytesAsync(mp3, ct).ConfigureAwait(false);
                            return new S3CachePayload(bytes, "audio/mp3");
                        },
                        cancellationToken: cancellationToken,
                        track: S3CacheTrack.Shared);

                    if (result is null)
                        return Results.NotFound();

                    var fileName = Path.GetFileName(voId);
                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"vo-{language}-{fileName}.mp3";

                    return Results.StreamAsFile(
                        result.Content,
                        $"{language}-{fileName}.mp3",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("某个语言的对话文件（使用voice Id）")
                .WithDescription("某个语言的对话文件（使用voice Id，支持跨版本长期S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/music/spaceship", async ([FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"music/spaceship-list-{normalizedLocale}.json",
                        defaultContentType: "application/json",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await bootstrapper.EnsureTableReadyAsync(ct).ConfigureAwait(false);
                            using var _ = CdnVfsFileSource.BeginIndexChunkCacheScope();
                            var list = await audioManager.GetSpaceshipMusicListAsync(normalizedLocale, ct).ConfigureAwait(false);
                            var bytes = JsonSerializer.SerializeToUtf8Bytes(list);
                            return new S3CachePayload(bytes, "application/json");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-spaceship-music-{normalizedLocale}.json";

                    return Results.StreamAsFile(
                        result.Content,
                        $"spaceship-music-{normalizedLocale}.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获取帝江号留声机音乐列表")
                .WithDescription("列出所有帝江号留声机曲目，包含歌曲名称、简介、对应地图ID、事件名与WEM ID（支持按版本S3缓存）")
                .WithTags("Audio");

            app.MapMethods("/audios/music/spaceship/{*itemId}", [HttpMethods.Head],
                    async ([FromRoute] string itemId, CancellationToken cancellationToken) =>
                    {
                        await bootstrapper.EnsureAudioReadyAsync(cancellationToken).ConfigureAwait(false);
                        await bootstrapper.EnsureTableReadyAsync(cancellationToken).ConfigureAwait(false);
                        return await audioManager.HasSpaceshipMusicAsync(itemId, cancellationToken).ConfigureAwait(false)
                            ? Results.Ok()
                            : Results.NotFound();
                    })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes);

            app.MapGet("/audios/music/spaceship/{*itemId}", async ([FromRoute] string itemId, CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var fileName = Path.GetFileName(itemId);
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"music/spaceship/{fileName}.mp3",
                        defaultContentType: "audio/mp3",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await bootstrapper.EnsureTableReadyAsync(ct).ConfigureAwait(false);
                            var wemId = await audioManager.ResolveSpaceshipMusicWemIdAsync(itemId, ct).ConfigureAwait(false);
                            if (wemId is null) return null;

                            // Reuse shared audio/wem/{wemId}.mp3 if already decoded to avoid duplicate transcoding
                            var existingWem = await s3Cache.TryGetStreamAsync(
                                version,
                                category: "audio",
                                key: $"wem/{wemId.Value}.mp3",
                                defaultContentType: "audio/mp3",
                                cancellationToken: ct,
                                track: S3CacheTrack.Shared).ConfigureAwait(false);
                            if (existingWem is not null)
                            {
                                await using (existingWem.Content.ConfigureAwait(false))
                                {
                                    var bytes = await ReadAllBytesAsync(existingWem.Content, ct).ConfigureAwait(false);
                                    return new S3CachePayload(bytes, "audio/mp3");
                                }
                            }

                            await using var mp3 = await audioManager.TryGetWemToMp3Async(wemId.Value, ct).ConfigureAwait(false);
                            if (mp3 is null) return null;
                            var decodedBytes = await ReadAllBytesAsync(mp3, ct).ConfigureAwait(false);
                            return new S3CachePayload(decodedBytes, "audio/mp3");
                        },
                        cancellationToken: cancellationToken,
                        track: S3CacheTrack.Shared);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"sfx-{fileName}";

                    return Results.StreamAsFile(
                        result.Content,
                        $"sfx-{fileName}.mp3",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("获得spaceship可播放的音乐")
                .WithDescription("按音乐物品id获取帝江号留声机可播放音乐MP3（支持跨版本长期S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/music/maps", async ([FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"music/maps-list-{normalizedLocale}.json",
                        defaultContentType: "application/json",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await bootstrapper.EnsureTableReadyAsync(ct).ConfigureAwait(false);
                            using var _ = CdnVfsFileSource.BeginIndexChunkCacheScope();
                            var list = await audioManager.GetMapBgmSummariesAsync(normalizedLocale, ct).ConfigureAwait(false);
                            var bytes = JsonSerializer.SerializeToUtf8Bytes(list);
                            return new S3CachePayload(bytes, "application/json");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-map-bgm-list-{normalizedLocale}.json";

                    return Results.StreamAsFile(
                        result.Content,
                        $"map-bgm-list-{normalizedLocale}.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获取所有地图BGM摘要列表")
                .WithDescription("列出所有包含BGM配置的地图/关卡及其名称、路由模式、关联留声机曲目与WEM数量（支持按版本S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/music/maps/{levelId}", async ([FromRoute] string levelId, [FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"music/maps/{levelId}-{normalizedLocale}.json",
                        defaultContentType: "application/json",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await bootstrapper.EnsureTableReadyAsync(ct).ConfigureAwait(false);
                            var detail = await audioManager.GetMapBgmDetailAsync(levelId, normalizedLocale, ct).ConfigureAwait(false);
                            if (detail is null) return null;
                            var bytes = JsonSerializer.SerializeToUtf8Bytes(detail);
                            return new S3CachePayload(bytes, "application/json");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-map-bgm-{levelId}-{normalizedLocale}.json";

                    return Results.StreamAsFile(
                        result.Content,
                        $"map-bgm-{levelId}-{normalizedLocale}.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获取指定地图的详细BGM信息")
                .WithDescription("解析指定地图/关卡的探索、战斗、基建、剧情及子区域BGM分支与WEM ID列表（支持按版本S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/pck/wem/{hash}/mp3", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"wem/{hash}.mp3",
                        defaultContentType: "audio/mp3",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await using var mp3 = await audioManager.TryGetWemToMp3Async(hash, ct).ConfigureAwait(false);
                            if (mp3 is null) return null;
                            var bytes = await ReadAllBytesAsync(mp3, ct).ConfigureAwait(false);
                            return new S3CachePayload(bytes, "audio/mp3");
                        },
                        cancellationToken: cancellationToken,
                        track: S3CacheTrack.Shared);

                    if (result is null)
                        return Results.NotFound();

                    var fileName = $"wem-{hash}.mp3";
                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"wem-{hash}";

                    return Results.StreamAsFile(
                        result.Content,
                        fileName,
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("将wem转码成mp3")
                .WithDescription("将wem转码成mp3，如果目标hash不是wem返回404（支持跨版本长期S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/chunks", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"bnk/{hash}.chunks.json",
                        defaultContentType: "application/json",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            var chunks = await audioManager.TryGetBankChunksAsync(hash, ct).ConfigureAwait(false);
                            if (chunks is null) return null;
                            var bytes = JsonSerializer.SerializeToUtf8Bytes(chunks);
                            return new S3CachePayload(bytes, "application/json");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-chunks-bnk-{hash}.json";

                    return Results.StreamAsFile(
                        result.Content,
                        $"bank-chunks-{hash}.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得某个bank的详细解析信息")
                .WithDescription("获得某个bank的详细解析信息(非bank会404，支持按版本S3缓存)")
                .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/tree", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"bnk/{hash}.tree.json",
                        defaultContentType: "application/json",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            var tree = await audioManager.FindHashAsync(hash, [], ct).ConfigureAwait(false);
                            var bytes = JsonSerializer.SerializeToUtf8Bytes(tree);
                            return new S3CachePayload(bytes, "application/json");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-search-bnk-{hash}.json";

                    return Results.StreamAsFile(
                        result.Content,
                        $"search-bnk-{hash}.json",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("按hash查找bnk及其位置")
                .WithDescription("按hash查找bnk及其位置，返回解析结果（支持按版本S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/raw", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    var version = versionProvider.CurrentVersion;
                    var result = await s3Cache.GetOrCreateAsync(
                        version,
                        category: "audio",
                        key: $"bnk/{hash}.bnk",
                        defaultContentType: "application/octet-stream",
                        factory: async ct =>
                        {
                            await bootstrapper.EnsureAudioReadyAsync(ct).ConfigureAwait(false);
                            await using var rawStream = await audioManager.TryExtractRawBankAsync(hash, ct)
                                .ConfigureAwait(false);
                            if (rawStream is null) return null;
                            var bytes = await ReadAllBytesAsync(rawStream, ct).ConfigureAwait(false);
                            return new S3CachePayload(bytes, "application/octet-stream");
                        },
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-raw-bnk-{hash}.bnk";

                    return Results.StreamAsFile(
                        result.Content,
                        $"{hash}.bnk",
                        etag: etag,
                        contentType: result.ContentType);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("全局提取一个bank")
                .WithDescription("按hash查找bnk并提取原始二进制流，不存在返回404（支持按版本S3缓存）")
                .WithTags("Audio");

            app.MapGet("/audios/pck/hashIds", async ([FromQuery] int page, [FromQuery] int pageSize, CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureAudioReadyAsync(cancellationToken).ConfigureAwait(false);
                    return Results.JsonAsFile(
                        audioManager.EnumerableBankIds(page, pageSize),
                        $"bank-hashIds-{page}-{pageSize}.json",
                        $"{versionProvider.CurrentVersion}-bank-hashIds-{page}-{pageSize}.json",
                        cancellationToken);
                })
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("遍历pck中的所有hash")
                .WithDescription("遍历pck中所有hash")
                .WithTags("Audio");
        }
    }
}
