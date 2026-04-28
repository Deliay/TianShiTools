using Microsoft.Extensions.DependencyInjection;

namespace TianShiTools.Database.Endfield.Extensions;

public static class EndfieldNetworkDataExtensions
{
    public static IServiceCollection AddNetworkDataTableHttpClient(this IServiceCollection services, string? baseUrl = null)
    {
        baseUrl ??= "https://endfield-assets.fffdan.com";

        services.AddSingleton<HttpClient>(_ => new HttpClient()
        {
            BaseAddress = new Uri(baseUrl),
        });

        return services;
    }
    
    public static IServiceCollection AddNetworkDataTable(this IServiceCollection services)
    {
        services.AddMemoryCache();
        var baseType = typeof(NetworkDataTable<,>);
        var allTypes = EndfieldDataExtensions.GetAllDataTableTypes()
            .Select(t => baseType.MakeGenericType(t.BaseType!.GenericTypeArguments[0], t.BaseType!.GenericTypeArguments[1]));
        
        foreach (var type in allTypes)
        {
            services.AddSingleton(type);
        }

        services.AddSingleton<NetworkI18NTable>();
        services.AddSingleton<NetworkExplorer>();
        services.AddSingleton<KnownNetworkTextTable>();
        return services;
    }

    public static IServiceCollection AddNetworkStorage<T>(this IServiceCollection services) where T : class, INetworkStorage
    {
        services.AddSingleton<INetworkStorage, T>();
        return services;
    }

    public static async ValueTask ConfigureEndfieldNetworkData(this IServiceProvider services)
    {
        await services.GetRequiredService<KnownNetworkTextTable>().InitializeAsync();
    }
}