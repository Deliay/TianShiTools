using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Api.Router;

public static class JsonRouter
{
    extension(WebApplication app)
    {
        public void RegisterJsonRouter()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<IVersionProvider>();

            app.MapGet("/vfs/JsonData/raw/{*path}", async ([FromRoute] string path, CancellationToken cancellationToken) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.JsonData, out var jsonDataBlock)
                        || !jsonDataBlock.TryGetFile(path, out var fileInfo)) return Results.NotFound();

                    var fileName = Path.GetFileName(path);
                    var md5 = fileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var stream = await jsonDataBlock.OpenVfsFulfilledStreamAsync(in fileInfo, cancellationToken);
                    return Results.StreamAsFile(stream, fileName,
                        $"Json-Raw-{bootstrapper.CurrentVersion}-{path}-{md5}");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得单条json原始数据")
                .WithDescription("获得单条json原始数据（原始MemoryPack）")
                .WithTags("JsonData");
            
            app.MapGet("/vfs/JsonData/AllBrief/{type}", async ([FromRoute] string type, CancellationToken cancellationToken) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.JsonData, out var jsonDataBlock)) return Results.NotFound();

                    var brief = await jsonDataBlock.GetJsonBriefInfoOfAsync(type, cancellationToken);
                    return Results.JsonAsFile(brief, $"brief-{type}.json",
                        $"Json-Brief-{bootstrapper.CurrentVersion}-{type}",
                        cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得某类json数据的brief信息")
                .WithDescription("获得某类json数据的brief信息（目前只支持MissionRuntimeAsset）")
                .WithTags("JsonData");
            
            app.MapGet("/json-data-raw/{*path}", async ([FromRoute] string path, CancellationToken cancellationToken) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.JsonData, out var jsonDataBlock)
                        || !jsonDataBlock.TryGetFile(path, out var fileInfo)) return Results.NotFound();

                    var fileName = Path.GetFileName(path);
                    var md5 = fileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var stream = await jsonDataBlock.OpenVfsFulfilledStreamAsync(in fileInfo, cancellationToken);
                    return Results.StreamAsFile(stream, fileName,
                        $"Json-Raw-{bootstrapper.CurrentVersion}-{path}-{md5}");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得单条json原始数据(deprecated)")
                .WithDescription("获得单条json原始数据（原始MemoryPack）(deprecated)")
                .WithTags("JsonData");

        }
    }
}