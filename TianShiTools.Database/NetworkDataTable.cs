using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database;

public class NetworkDataTable<TData>(HttpClient client, IMemoryCache cache)
{
    protected virtual string GetTableBriefKey()
    {
        return $"{GetTableCacheKey()}_brief";
    }
    
    protected virtual string GetTableName()
    {
        return typeof(TData).Name;
    }

    protected virtual string GetTableCacheKey()
    {
        return TableName;
    }

    protected virtual string GetTableItemCacheKey(string key)
    {
        return $"{TableName}_{key}";
    }

    private string TableName => GetTableName();

    public async ValueTask<HashSet<string>> GetKeysAsync(CancellationToken cancellationToken = default)
    {
        return await cache.GetOrCreateAsync(GetTableCacheKey(), async (_) =>
        {
            return await client.GetFromJsonAsync<HashSet<string>>($"table/{TableName}", cancellationToken)
                ?? [];
        }) ?? [];
    }

    public async ValueTask<TData> GetValueAsync(string key, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync(GetTableItemCacheKey(key), async (_) =>
        {
            return await client.GetFromJsonAsync<TData>($"table/{TableName}/{key}", cancellationToken);
        }))!;
    }

    public async ValueTask<IEnumerable<TData>> GetBriefAllAsync(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync(GetTableBriefKey(), async (_) =>
        {
            return await client.GetFromJsonAsync<List<TData>>($"table/{TableName}/brief", cancellationToken);
        }))!;
    }

    public async ValueTask<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        return (await GetKeysAsync(cancellationToken)).Contains(key);
    }
}
