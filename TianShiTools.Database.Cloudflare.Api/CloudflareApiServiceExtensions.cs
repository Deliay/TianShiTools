using System.Net;
using TianShiTools.AssetBundle;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Endfield;
using TianShiTools.Database.Cloudflare.Api.Indexing;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Cloudflare.Api.Streaming;
using TianShiTools.Database.Common.Endfield.GameVersion;

namespace TianShiTools.Database.Cloudflare.Api;

public static class CloudflareApiServiceExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCloudflareApiComponents(IConfiguration configuration)
        {
            services.AddAssetBundle();
            services.AddGameVersionService();

            services.AddHttpClient(CloudflareCdnVfsFileSource.HttpClientName, client =>
                {
                    client.Timeout = TimeSpan.FromMinutes(5);
                })
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    AutomaticDecompression = DecompressionMethods.None,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                    MaxConnectionsPerServer = 16,
                });

            services.Configure<R2StorageOptions>(configuration.GetSection(R2StorageOptions.SectionName));
            services.Configure<CloudflareApiOptions>(configuration.GetSection(CloudflareApiOptions.SectionName));

            services.AddSingleton<R2StorageService>();
            services.AddSingleton<ShardedIndexService>();
            services.AddSingleton<StreamingHgmmapIndexer>();
            services.AddSingleton<SearchIndexExporter>();
            services.AddSingleton<CloudflareTableService>();
            services.AddSingleton<CloudflareAudioManager>();
            services.AddSingleton<CloudflareVfsBootstrapService>();
            services.AddSingleton<IVersionProvider>(sp => sp.GetRequiredService<CloudflareVfsBootstrapService>());

            return services;
        }
    }
}
