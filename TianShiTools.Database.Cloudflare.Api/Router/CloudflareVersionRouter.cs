using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Common.Http;

namespace TianShiTools.Database.Cloudflare.Api.Router;

public static class CloudflareVersionRouter
{
    extension(WebApplication app)
    {
        public void RegisterCloudflareVersionRouters()
        {
            var game = app.Services.GetRequiredService<GameVersionService>();
            var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();

            app.MapGet("/version", async (CancellationToken cancellationToken) =>
                {
                    await bootstrapper.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                    var version = bootstrapper.CurrentVersion;
                    return Results.TextAsFile(version, "version.txt", $"{version}-version");
                })
                .AddResponseCacheHeader(60)
                .WithName("游戏版本")
                .WithTags("Game");

            app.MapGet("/game/network-config", async (CancellationToken cancellationToken) =>
                {
                    var cfg = await game.GetNetworkConfigAsync(cancellationToken).ConfigureAwait(false);
                    return Results.JsonAsFile(cfg, "game-network-config.json", $"{bootstrapper.CurrentVersion}-network-config", cancellationToken);
                })
                .AddResponseCacheHeader(60)
                .WithName("Game Network Config")
                .WithTags("Game");

            app.MapGet("/game/game-config", async (CancellationToken cancellationToken) =>
                {
                    var cfg = await game.GetGameConfigAsync(cancellationToken).ConfigureAwait(false);
                    return Results.JsonAsFile(cfg, "game-game-config.json", $"{bootstrapper.CurrentVersion}-game-config", cancellationToken);
                })
                .AddResponseCacheHeader(60)
                .WithName("Game Config")
                .WithTags("Game");
        }
    }
}
