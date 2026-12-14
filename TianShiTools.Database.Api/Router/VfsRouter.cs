using BydTools.VFS;
using Microsoft.AspNetCore.Mvc;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;
using TianShiTools.Database.Common.Router;

namespace TianShiTools.Database.Api.Router;

public static class VfsRouter
{
    extension(WebApplication app)
    {
        public void RegisterVfsRouter()
        {
            var vfsDir = app.Services.GetRequiredService<VfsDirectory>();
            var bootstrapper = app.Services.GetRequiredService<IVersionProvider>();

            app.MapGet("/vfs", (CancellationToken cancellationToken)
                    => Results.JsonAsFile(vfsDir.BlockTypes, "vfs.json", $"{bootstrapper.CurrentVersion}-vfs", cancellationToken))
                .CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("VFS块类型列表")
                .WithDescription("获取虚拟文件系统中所有可用的块类型")
                .WithTags("Vfs");

            app.MapGet("/vfs/{blockType}", ([FromRoute] string blockType, CancellationToken cancellationToken) =>
                !Enum.TryParse<EVFSBlockType>(blockType, out var enumBlockType)
                || !vfsDir.TryGetValue(enumBlockType, out var vfsBlockType)
                    ? Results.NotFound()
                    : Results.JsonAsFile(vfsBlockType.Files,
                        fileName: $"vfs_bundle_{blockType}.json",
                        etag: $"{bootstrapper.CurrentVersion}-{blockType}",
                        cancellationToken: cancellationToken)).CacheOutput()
                .AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("VFS块文件列表")
                .WithDescription("获取指定VFS块类型下的所有文件列表")
                .WithTags("Vfs");
            
            
            app.MapGet("/vfs/{blockType}/tree/{*folder}", ([FromRoute] string blockType, [FromRoute] string? folder = FileTree.Root, CancellationToken cancellationToken = default) =>
                {
                    if (!Enum.TryParse<EVFSBlockType>(blockType, out var enumBlockType)
                    || !vfsDir.TryGetValue(enumBlockType, out var block)) return Results.NotFound();

                    return Results.JsonAsFile(block.Tree.GetFolders(folder ?? FileTree.Root),
                        fileName: $"vfs_json_tree_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-json-tree-{folder}",
                        cancellationToken: cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得vfs块目录列表")
                .WithDescription("获得vfs块目录的列表")
                .WithTags("Vfs");

            app.MapGet("/vfs/{blockType}/files/{*folder}", ([FromRoute] string blockType, [FromRoute] string? folder = FileTree.Root, CancellationToken cancellationToken = default) =>
                {
                    if (!Enum.TryParse<EVFSBlockType>(blockType, out var enumBlockType)
                        || !vfsDir.TryGetValue(enumBlockType, out var block)) return Results.NotFound();

                    return Results.JsonAsFile(block.Tree.GetFiles(folder ?? FileTree.Root),
                        fileName: $"vfs_json_tree_{(folder ?? "").Replace('/', '_')}.json",
                        etag: $"{bootstrapper.CurrentVersion}-json-tree-{folder}",
                        cancellationToken: cancellationToken);
                }).CacheOutput().AddResponseCacheHeader(RouterConstants.CacheExpireTimes)
                .WithName("获得块目录下的文件列表")
                .WithDescription("获得块目录下的文件列表")
                .WithTags("Vfs");

        }
    }
}