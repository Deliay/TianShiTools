using Microsoft.Extensions.DependencyInjection;
using TianShiTools.AssetBundle.Vfs;

namespace TianShiTools.AssetBundle;

public static class AssetBundleServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddAssetBundle()
        {
            services.AddSingleton<VfsDirectory>();
            services.AddTransient<VfsBlock>();
            return services;
        }
    }

    extension(IServiceProvider services)
    {
        public void InitializeVfsManager(string? path = null)
        {
            var manager = services.GetRequiredService<VfsDirectory>();

            manager.Initialize(path);
        }

        public void InitializeVfsManager(IVfsFileSource fileSource)
        {
            var manager = services.GetRequiredService<VfsDirectory>();

            manager.Initialize(fileSource);
        }

        public Task InitializeVfsManagerAsync(string? path = null, CancellationToken cancellationToken = default)
        {
            var manager = services.GetRequiredService<VfsDirectory>();

            return manager.InitializeAsync(path, cancellationToken);
        }

        public Task InitializeVfsManagerAsync(IVfsFileSource fileSource, CancellationToken cancellationToken = default)
        {
            var manager = services.GetRequiredService<VfsDirectory>();

            return manager.InitializeAsync(fileSource, cancellationToken);
        }
    }
}
