using Microsoft.Extensions.DependencyInjection;

namespace TianShiTools.Database.Endfield.Extensions;

public static class EndfieldNetworkDataExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNetworkDataTableHttpClient(string? baseUrl = null)
        {
            baseUrl ??= "https://endfield-assets.fffdan.com";

            services.AddSingleton<HttpClient>(_ => new HttpClient()
            {
                BaseAddress = new Uri(baseUrl),
            });

            return services;
        }
        
        public IServiceCollection AddNetworkDataTable()
        {
            services.AddMemoryCache();
            var baseType = typeof(NetworkDataTable<>);
            var allTypes = EndfieldDataExtensions.GetAllDataTableTypes()
                .Select(t =>
                    t.BaseType!.GenericTypeArguments[1] ??
                    throw new InvalidOperationException("A non DataTable loaded"))
                .Select(t => baseType.MakeGenericType(t));
            
            foreach (var type in allTypes)
            {
                services.AddSingleton(type);
            }

            services.AddSingleton<NetworkI18NTable>();
            services.AddSingleton<NetworkExplorer>();
            return services;
        }
    }
}