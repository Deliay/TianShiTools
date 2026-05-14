using Microsoft.Extensions.DependencyInjection;

namespace TianShiTools.Database.Endfield.Extensions;

public static class EndfieldNetworkDataExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNetworkDataTableHttpClient(string? baseUrl = null)
        {
            baseUrl ??= "https://endfield-assets.fffdan.com";

            services.AddSingleton<HttpClient>(_ => new HttpClient(new EndfieldMessageHandler())
            {
                BaseAddress = new Uri(baseUrl),
            });

            return services;
        }

        public IServiceCollection AddNetworkDataTable()
        {
            services.AddMemoryCache();
            var baseType = typeof(NetworkDataTable<,>);
            var allTypes = EndfieldDataExtensions.GetAllDataTableTypes()
                .Select(t => baseType.MakeGenericType(t.BaseType!.GenericTypeArguments[0], t.BaseType!.GenericTypeArguments[1]));
        
            foreach (var type in allTypes)
            {
                services.AddSingleton(type);
                services.AddSingleton(typeof(INetworkDataTable), sp => sp.GetRequiredService(type));
            }

            services.AddSingleton<NetworkI18NTable>();
            services.AddSingleton<NetworkExplorer>();
            return services;
        }
    }
}