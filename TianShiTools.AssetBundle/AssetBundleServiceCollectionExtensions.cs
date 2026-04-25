using Microsoft.Extensions.DependencyInjection;
using TianShiTools.AssetBundle.Vfs;

namespace TianShiTools.AssetBundle;

public static class AssetBundleServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddAssetBundle()
        {
            services.AddSingleton<VfsManager>();
            services.AddTransient<VfsDirectory>();
            services.AddTransient<VfsBlock>();
            return services;
        }
    }

    extension(IServiceProvider services)
    {
        public void InitializeVfsManager(string? path = null)
        {
            var manager = services.GetRequiredService<VfsManager>();
            
            manager.Initialize(path);
        }
    }
}