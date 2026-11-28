using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Endfield.GameVersion;
using TianShiTools.Database.Api.Http;

namespace TianShiTools.Database.Api.Router;

public static class GameVersionRouter
{
    extension(WebApplication app)
    {
        public void RegisterGameVersionRouters()
        {
            var game = app.Services.GetRequiredService<GameVersionService>();
            var bootstrapper = app.Services.GetRequiredService<VfsBoostrapService>();

            app.MapGet("/version",
                    () => Results.TextAsFile(bootstrapper.CurrentVersion, "version.txt", $"{bootstrapper.CurrentVersion}-version"))
                .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(1)))
                .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 1)
                .WithName("游戏版本")
                .WithDescription("获取API对应的明日方舟终末地游戏版本")
                .WithTags("Game");

            app.MapGet("/game/network-config", async (CancellationToken cancellationToken) => Results.JsonAsFile(
                    await game.GetNetworkConfigAsync(cancellationToken),
                    "game-network-config.json",
                    $"{bootstrapper.CurrentVersion}-network-config",
                    cancellationToken))
                .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(1)))
                .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 1)
                .WithName("Game Network Config")
                .WithDescription("Game Network Config")
                .WithTags("Game");


            app.MapGet("/game/game-config", async (CancellationToken cancellationToken) => Results.JsonAsFile(
                    await game.GetGameConfigAsync(cancellationToken),
                    "game-game-config.json",
                    $"{bootstrapper.CurrentVersion}-game-config",
                    cancellationToken))
                .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(1)))
                .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 1)
                .WithName("Game Config")
                .WithDescription("Game Config")
                .WithTags("Game");

        }
    }
}