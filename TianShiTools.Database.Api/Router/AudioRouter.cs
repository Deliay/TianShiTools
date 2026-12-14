using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Api.Router;

public static class AudioRouter
{
    extension(WebApplication app)
    {
        public void RegisterAudioRouters()
        {
            var audioManager = app.Services.GetRequiredService<AudioManager>();
            var bootstrapper = app.Services.GetRequiredService<IVersionProvider>();
            app.MapGet("/audios/dialogs",
                    (CancellationToken cancellationToken) => Results.JsonAsFile(audioManager.Languages, "audio-languages.json",
                        $"{bootstrapper.CurrentVersion}-audio-languages", cancellationToken))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("当前支持的对话音频语言列表")
                .WithDescription("列出当前支持的音频语言列表")
                .WithTags("Audio");
            
            app.MapGet("/audios/dialogs/files",
                    (CancellationToken cancellationToken) => Results.JsonAsFile(audioManager.AudioFiles, "audio-languages.json",
                        $"{bootstrapper.CurrentVersion}-audio-languages", cancellationToken))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("对话音频列表")
                .WithDescription("对话音频列表")
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/file/{language}/{*path}", async ([FromRoute] string language, [FromRoute] string path, CancellationToken cancellationToken) =>
                {
                    var file = await audioManager.TryExtractAudioFileAsync(language, path, null, cancellationToken);
                    if (file is null) return Results.NotFound();
                    var fileName = Path.GetFileName(path);
                    return Results.StreamAsFile(file, $"{language}-{fileName}.mp3",
                        contentType: "audio/mp3",
                        etag: $"{bootstrapper.CurrentVersion}-audio-{language}-{fileName}.mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("某个语言的对话文件")
                .WithDescription("某个语言的对话文件")
                .WithTags("Audio");
            
            app.MapMethods("/audios/dialogs/vo/{language}/{*voId}", [HttpMethods.Head],
                    async ([FromRoute] string language, [FromRoute] string voId, CancellationToken cancellationToken) =>
                        await audioManager.HasAudioByVoiceIdAsync(language, voId, cancellationToken)
                            ? Results.Ok()
                            : Results.NotFound())
                .CacheOutput().AddResponseCacheHeader(RouterConstants.AssetsExpireTimes);

            app.MapMethods("/audios/music/spaceship/{*itemId}", [HttpMethods.Head],
                    async ([FromRoute] string itemId, CancellationToken cancellationToken) =>
                        await audioManager.HasSpaceShipMusicAsync(itemId, cancellationToken)
                            ? Results.Ok()
                            : Results.NotFound())
                .CacheOutput().AddResponseCacheHeader(RouterConstants.AssetsExpireTimes);

            app.MapGet("/audios/dialogs/vo/{language}/{*voId}", async ([FromRoute] string language, [FromRoute] string voId, CancellationToken cancellationToken) =>
                {
                    var file = await audioManager.TryExtractAudioByVoiceIdAsync(language, voId, cancellationToken);
                    if (file is null) return Results.NotFound();
                    var fileName = Path.GetFileName(voId);
                    return Results.StreamAsFile(file, $"{language}-{fileName}.mp3",
                        contentType: "audio/mp3",
                        etag: $"{bootstrapper.CurrentVersion}-audio-{language}-{fileName}.mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("某个语言的对话文件（使用voice Id）")
                .WithDescription("某个语言的对话文件(使用voice Id)")
                .WithTags("Audio");

            app.MapGet("/audios/music/spaceship", async ([FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var list = await audioManager.GetSpaceshipMusicListAsync(normalizedLocale, cancellationToken);
                    return Results.JsonAsFile(list, $"spaceship-music-{normalizedLocale}.json",
                        etag: $"{bootstrapper.CurrentVersion}-spaceship-music-{normalizedLocale}.json",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获取帝江号留声机音乐列表")
                .WithDescription("列出所有帝江号留声机曲目，包含歌曲名称、简介、对应地图ID、事件名与WEM ID")
                .WithTags("Audio");

            app.MapGet("/audios/music/maps", async ([FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var list = await audioManager.GetMapBgmSummariesAsync(normalizedLocale, cancellationToken);
                    return Results.JsonAsFile(list, $"map-bgm-list-{normalizedLocale}.json",
                        etag: $"{bootstrapper.CurrentVersion}-map-bgm-list-{normalizedLocale}.json",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获取所有地图BGM摘要列表")
                .WithDescription("列出所有包含BGM配置的地图/关卡及其名称、路由模式、关联留声机曲目与WEM数量")
                .WithTags("Audio");

            app.MapGet("/audios/music/maps/{levelId}", async ([FromRoute] string levelId, [FromQuery] string? locale, CancellationToken cancellationToken) =>
                {
                    var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? "CN" : locale;
                    var detail = await audioManager.GetMapBgmDetailAsync(levelId, normalizedLocale, cancellationToken);
                    if (detail is null) return Results.NotFound();
                    return Results.JsonAsFile(detail, $"map-bgm-{levelId}-{normalizedLocale}.json",
                        etag: $"{bootstrapper.CurrentVersion}-map-bgm-{levelId}-{normalizedLocale}.json",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获取指定地图的详细BGM信息")
                .WithDescription("解析指定地图/关卡的探索、战斗、基建、剧情及子区域BGM分支与WEM ID列表")
                .WithTags("Audio");

            app.MapGet("/audios/music/spaceship/{*itemId}", async ([FromRoute] string itemId, CancellationToken cancellationToken) =>
                {
                    var file = await audioManager.TryGetSpaceShipMusicAsync(itemId, cancellationToken);
                    if (file is null) return Results.NotFound();
                    var fileName = Path.GetFileName(itemId);
                    return Results.StreamAsFile(file, $"sfx-{fileName}.mp3",
                        contentType: "audio/mp3",
                        etag: $"{bootstrapper.CurrentVersion}-audio-sfx-{fileName}.mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("获得spaceship可播放的音乐")
                .WithDescription("音乐物品id")
                .WithTags("Audio");

            app.MapGet("/audios/pck/wem/{hash}/mp3", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    var mp3 = await audioManager.TryGetWemToAsync(hash, cancellationToken);
                    if (mp3 is null) return Results.NotFound();
                    var fileName = $"wem-{hash}.mp3";
                    return Results.StreamAsFile(mp3, fileName,
                        etag: $"{bootstrapper.CurrentVersion}-wem-{hash}.mp3",
                        contentType: "audio/mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.AssetsExpireTimes)
                .WithName("将wem转码成mp3")
                .WithDescription("将wem转码成mp3，如果目标hash不是wem返回404")
                .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/chunks", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
                {
                    var chunks = await audioManager.TryGetBankChunksAsync(hash, cancellationToken);
                    if (chunks is null) return Results.NotFound();
                    return Results.JsonAsFile(chunks, $"bank-chunks-{hash}.json",
                        etag: $"{bootstrapper.CurrentVersion}-chunks-bnk-{hash}.json",
                        cancellationToken: cancellationToken);
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得某个bank的详细解析信息")
                .WithDescription("获得某个bank的详细解析信息(非bank会404)")
                .WithTags("Audio");
            
            app.MapGet("/audios/pck/bnk/{hash}/tree", async ([FromRoute] ulong hash, CancellationToken cancellationToken) =>
            {
                var tree = await audioManager.FindHashAsync(hash, [], cancellationToken);
                return Results.JsonAsFile(tree, $"search-bnk-{hash}.json",
                    etag: $"{bootstrapper.CurrentVersion}-search-bnk-{hash}.json",
                    cancellationToken: cancellationToken);
            })
            .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
            .WithName("按hash查找bnk及其位置")
            .WithDescription("按hash查找bnk及其位置，如果是wem会返回404，如果是bnk则返回解析结果")
            .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/raw", ([FromRoute] ulong hash) =>
                {
                    if (!audioManager.TryExtractRawBank(hash, [], out var stream)) return Results.NotFound(); 
                    return Results.StreamAsFile(stream, $"{hash}.bnk",
                        etag: $"{bootstrapper.CurrentVersion}-raw-bnk-{hash}.bnk");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("全局提取一个bank")
                .WithDescription("按hash查找bnk，如果是没有会返回404")
                .WithTags("Audio");

            app.MapGet("/audios/pck/hashIds", ([FromQuery] int page, [FromQuery] int pageSize, CancellationToken cancellationToken) =>
                {
                    return Results.JsonAsFile(audioManager.EnumerableBankIds(page, pageSize),
                        $"bank-hashIds-{page}-{pageSize}.json",
                        $"{bootstrapper.CurrentVersion}-bank-hashIds-{page}-{pageSize}.json",
                        cancellationToken);
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("遍历pck中的所有hash")
                .WithDescription("遍历pck中所有hash")
                .WithTags("Audio");
        }
    }
}