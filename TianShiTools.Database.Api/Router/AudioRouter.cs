using Microsoft.AspNetCore.Mvc;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.AssetBundle.Vfs.Pck;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Http;

namespace TianShiTools.Database.Api.Router;

public static class AudioRouter
{
    extension(WebApplication app)
    {
        public void RegisterAudioRouters()
        {
            var audioManager = app.Services.GetRequiredService<AudioManager>();
            var bootstrapper = app.Services.GetRequiredService<VfsBoostrapService>();
            app.MapGet("/audios/dialogs",
                    async () => Results.JsonAsFile(audioManager.Languages, "audio-languages.json",
                        $"{bootstrapper.CurrentVersion}-audio-languages"))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("当前支持的对话音频语言列表")
                .WithDescription("列出当前支持的音频语言列表")
                .WithTags("Audio");
            
            app.MapGet("/audios/dialogs/files",
                    async () => Results.JsonAsFile(audioManager.AudioFiles, "audio-languages.json",
                        $"{bootstrapper.CurrentVersion}-audio-languages"))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("对话音频列表")
                .WithDescription("对话音频列表")
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/file/{language}/{*path}", ([FromRoute] string language, [FromRoute] string path) =>
                {
                    if (!audioManager.TryExtractAudioFile(language, path, null, out var file)) return Results.NotFound();
                    var fileName = Path.GetFileName(path);
                    return Results.StreamAsFile(file, $"{language}-{fileName}.mp3",
                        contentType: "audio/mp3",
                        etag: $"{bootstrapper.CurrentVersion}-audio-{language}-{fileName}.mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("某个语言的对话文件")
                .WithDescription("某个语言的对话文件")
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/vo/{language}/{*voId}", ([FromRoute] string language, [FromRoute] string voId) =>
                {
                    
                    if (!audioManager.TryExtractAudioByVoiceId(language, voId, out var file)) return Results.NotFound();
                    var fileName = Path.GetFileName(voId);
                    return Results.StreamAsFile(file, $"{language}-{fileName}.mp3",
                        contentType: "audio/mp3",
                        etag: $"{bootstrapper.CurrentVersion}-audio-{language}-{fileName}.mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("某个语言的对话文件（使用voice Id）")
                .WithDescription("某个语言的对话文件(使用voice Id)")
                .WithTags("Audio");

            app.MapGet("/audios/dialogs/ao/{*audioId}", ([FromRoute] string audioId) =>
                {
                    if (!audioManager.TryExtractAudioFile("sfx", null, audioId, out var file)) return Results.NotFound();
                    var fileName = Path.GetFileName(audioId);
                    return Results.StreamAsFile(file, $"sfx-{fileName}.mp3",
                        contentType: "audio/mp3",
                        etag: $"{bootstrapper.CurrentVersion}-audio-sfx-{fileName}.mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("音效或音乐文件（使用audio Id）")
                .WithDescription("音效或音乐文件(使用audio Id)")
                .WithTags("Audio");

            app.MapGet("/audios/wem/{hash}/mp3", ([FromRoute] string hash, [FromQuery] string bitrate = "320") =>
                {
                    if (!audioManager.TryGetWemTo(ulong.Parse(hash), int.Parse(bitrate), out var mp3)) return Results.NotFound();
                    var fileName = $"wem-{hash}-{bitrate}kbps.mp3";
                    return Results.StreamAsFile(mp3, fileName,
                        etag: $"{bootstrapper.CurrentVersion}-wem-{hash}-{bitrate}.mp3",
                        contentType: "audio/mp3");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("将wem转码成mp3")
                .WithDescription("将wem转码成mp3，如果目标hash不是wem返回404")
                .WithTags("Audio");

            app.MapGet("/audios/bnk/{hash}/chunks", ([FromRoute] string hash) =>
                {
                    if (!audioManager.TryGetBankChunks(ulong.Parse(hash), out var chunks)) return Results.NotFound();
                    return Results.JsonAsFile(chunks, $"bank-chunks-{hash}.json",
                        etag: $"{bootstrapper.CurrentVersion}-chunks-bnk-{hash}.json");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得某个bank的详细解析信息")
                .WithDescription("获得某个bank的详细解析信息(非bank会404)")
                .WithTags("Audio");
            
            app.MapGet("/audios/bnk/{hash}/tree", ([FromRoute] string hash) =>
            {
                return Results.JsonAsFile(audioManager.FindHash(ulong.Parse(hash), []), $"search-bnk-{hash}.json",
                    etag: $"{bootstrapper.CurrentVersion}-search-bnk-{hash}.json");
            })
            .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
            .WithName("按hash查找bnk及其位置")
            .WithDescription("按hash查找bnk及其位置，如果是wem会返回404，如果是bnk则返回解析结果")
            .WithTags("Audio");

            app.MapGet("/audios/pck/bnk/{hash}/raw", ([FromRoute] string hash) =>
                {
                    if (!audioManager.TryExtractRawBank(ulong.Parse(hash), [], out var stream)) return Results.NotFound(); 
                    return Results.StreamAsFile(stream, $"{hash}.bnk",
                        etag: $"{bootstrapper.CurrentVersion}-raw-bnk-{hash}.bnk");
                })
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("全局提取一个bank")
                .WithDescription("按hash查找bnk，如果是没有会返回404")
                .WithTags("Audio");
        }
    }
}