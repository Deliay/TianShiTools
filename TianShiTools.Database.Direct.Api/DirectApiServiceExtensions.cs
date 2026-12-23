using System.Net;
using TianShiTools.AssetBundle;
using TianShiTools.Database.Common.Endfield.GameVersion;
using TianShiTools.Database.Direct.Api.Cache;
using TianShiTools.Database.Direct.Api.Cdn;
using TianShiTools.Database.Direct.Api.Endfield;

namespace TianShiTools.Database.Direct.Api;

public static class DirectApiServiceExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDirectApiComponents(IConfiguration configuration)
        {
            services.AddAssetBundle();
            services.AddGameVersionService();

            services.AddHttpClient(CdnVfsFileSource.HttpClientName, client =>
                {
                    client.Timeout = TimeSpan.FromMinutes(5);
                })
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    AutomaticDecompression = DecompressionMethods.None,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                    MaxConnectionsPerServer = 32,
                });

            services.Configure<S3CacheOptions>(configuration.GetSection(S3CacheOptions.SectionName));
            services.AddMemoryCache();
            services.AddSingleton<S3CacheService>();
            services.AddSingleton<DirectTableService>();
            services.AddSingleton<DirectAudioManager>();
            services.AddSingleton<CdnVfsBootstrapService>();
            services.AddSingleton<IVersionProvider>(sp => sp.GetRequiredService<CdnVfsBootstrapService>());

            return services;
        }
    }
}
