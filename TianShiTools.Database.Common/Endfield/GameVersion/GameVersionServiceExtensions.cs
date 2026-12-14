using Microsoft.Extensions.DependencyInjection;

namespace TianShiTools.Database.Common.Endfield.GameVersion;

public static class GameVersionServiceExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddGameVersionService()
        {
            services.AddHttpClient(GameVersionService.HttpClientName);
            services.AddSingleton<GameVersionService>();
            return services;
        }
    }
}
