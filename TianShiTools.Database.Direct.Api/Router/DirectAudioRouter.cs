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
                        cancellationToken: cancellationToken);

                    if (result is null)
                        return Results.NotFound();

                    var fileName = $"wem-{hash}.mp3";
                    var etag = result.ETag is { Length: > 0 }
                        ? result.ETag
                        : $"{version}-wem-{hash}.mp3";

                    return Results.StreamAsFile(
                        result.Content,
                        fileName,
                        etag: etag,
                        contentType: result.ContentType);
                })
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("将wem转码成mp3")
                .WithDescription("将wem转码成mp3，如果目标hash不是wem返回404（支持按版本S3缓存）")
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
                .CacheOutput()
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
                .CacheOutput()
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
                .CacheOutput()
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
                .CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("遍历pck中的所有hash")
                .WithDescription("遍历pck中所有hash")
                .WithTags("Audio");
        }
    }
}
