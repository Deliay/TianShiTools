using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;

namespace TianShiTools.Database.Common.Router;

public static class GameVersionRouter
{
    extension(WebApplication app)
    {
        public void RegisterGameVersionRouters()
        {
            var game = app.Services.GetRequiredService<GameVersionService>();
            var versionProvider = app.Services.GetRequiredService<IVersionProvider>();

            app.MapGet("/version",
                    () => Results.TextAsFile(versionProvider.CurrentVersion, "version.txt", $"{versionProvider.CurrentVersion}-version"))
                .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(1)))
                .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 1)
                .WithName("游戏版本")
                .WithDescription("获取API对应的明日方舟终末地游戏版本")
                .WithTags("Game");

            app.MapGet("/game/network-config", async (CancellationToken cancellationToken) => Results.JsonAsFile(
                    await game.GetNetworkConfigAsync(cancellationToken),
                    "game-network-config.json",
                    $"{versionProvider.CurrentVersion}-network-config",
                    cancellationToken))
                .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(1)))
                .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 1)
                .WithName("Game Network Config")
                .WithDescription("Game Network Config")
                .WithTags("Game");

            app.MapGet("/game/game-config", async (CancellationToken cancellationToken) => Results.JsonAsFile(
                    await game.GetGameConfigAsync(cancellationToken),
                    "game-game-config.json",
                    $"{versionProvider.CurrentVersion}-game-config",
                    cancellationToken))
                .CacheOutput(cfg => cfg.Expire(TimeSpan.FromMinutes(1)))
                .AddResponseCacheHeader((int)TimeSpan.SecondsPerMinute * 1)
                .WithName("Game Config")
                .WithDescription("Game Config")
                .WithTags("Game");
        }
    }
}
