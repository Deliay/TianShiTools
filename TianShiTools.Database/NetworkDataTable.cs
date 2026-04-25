using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database;

public class NetworkDataTable<TData>(HttpClient client, IMemoryCache cache)
{
    private static string TableName { get; } = typeof(TData).Name;

    private async ValueTask<HashSet<string>> GetKeysAsync(CancellationToken cancellationToken = default)
    {
        return await cache.GetOrCreateAsync(TableName, async (_) =>
        {
            return await client.GetFromJsonAsync<HashSet<string>>($"table/{TableName}", cancellationToken)
                ?? [];
        }) ?? [];
    }
    
    private async ValueTask<TData> GetKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync($"{TableName}_{key}", async (_) =>
        {
            return await client.GetFromJsonAsync<TData>($"table/{TableName}/{key}", cancellationToken);
        }))!;
    }
    
    public async ValueTask<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        return (await GetKeysAsync(cancellationToken)).Contains(key);
    }

    public async ValueTask<TData?> GetValueAsync(string key, CancellationToken cancellationToken = default)
    {
        return await GetKeyAsync(key, cancellationToken);
    }
}