using BydTools.Utils.Extensions;
using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Http;

namespace TianShiTools.Database.Api.Router;

public static class JsonRouter
{
    extension(WebApplication app)
    {
        public void RegisterJsonRouter()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<VfsBoostrapService>();

            app.MapGet("/vfs/JsonData/raw/{*path}", ([FromRoute] string path) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.JsonData, out var jsonDataBlock)
                        || !jsonDataBlock.TryGetFile(path, out var fileInfo)) return Results.NotFound();

                    var fileName = Path.GetFileName(path);
                    var md5 = fileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var stream = jsonDataBlock.OpenVfsFulfilledStream(in fileInfo);
                    return Results.StreamAsFile(stream, fileName,
                        $"Json-Raw-{bootstrapper.CurrentVersion}-{path}-{md5}");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得单条json原始数据")
                .WithDescription("获得单条json原始数据（原始MemoryPack）")
                .WithTags("JsonData");
            
            
            app.MapGet("/json-data-raw/{*path}", ([FromRoute] string path) =>
                {
                    if (!vfsDir.TryGetValue(EVFSBlockType.JsonData, out var jsonDataBlock)
                        || !jsonDataBlock.TryGetFile(path, out var fileInfo)) return Results.NotFound();

                    var fileName = Path.GetFileName(path);
                    var md5 = fileInfo.fileDataMD5.ToHexStringLittleEndian();
                    var stream = jsonDataBlock.OpenVfsFulfilledStream(in fileInfo);
                    return Results.StreamAsFile(stream, fileName,
                        $"Json-Raw-{bootstrapper.CurrentVersion}-{path}-{md5}");
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得单条json原始数据(deprecated)")
                .WithDescription("获得单条json原始数据（原始MemoryPack）(deprecated)")
                .WithTags("JsonData");

        }
    }
}