using System.ComponentModel.Design;
using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database;

public class NetworkDataTable<TTable, TData>(HttpClient client, IMemoryCache cache)
    : NetworkDataTable<TData>(client, cache)
    where TTable : DataTable<TTable, TData>
{
    protected override string GetTableName()
    {
        return typeof(TTable).Name;
    }
}

public class NetworkDataTable<TData>(HttpClient client, IMemoryCache cache) 
{
    protected virtual string GetTableBriefKey()
    {
        return $"{GetTableCacheKey()}_brief";
    }
    protected virtual string GetTableAllKey()
    {
        return $"{GetTableCacheKey()}_all";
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

    protected virtual string GetTablePath()
    {
        return $"table/{TableName}";
    }

    protected virtual string GetTableKeyPath(string key)
    {
        return $"table/{TableName}/{key}";
    }

    private string TableName => GetTableName();

    protected virtual async ValueTask<TData?> GetValueCoreAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            return await client.GetFromJsonAsync<TData>(GetTableKeyPath(key), cancellationToken);
        }
        catch
        {
            return default;
        }
    }

    private MemoryCacheEntryOptions cacheOptions = new()
    {
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };
    
    public virtual async ValueTask<HashSet<string>> GetKeysAsync(CancellationToken cancellationToken = default)
    {
        return await cache.GetOrCreateAsync(GetTableCacheKey(), async (_) =>
        {
            return await client.GetFromJsonAsync<HashSet<string>>(GetTablePath(), cancellationToken)
                ?? [];
        }, cacheOptions) ?? [];
    }

    public async ValueTask<TData> GetValueAsync(string key, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync(GetTableItemCacheKey(key),
            async (_) => await GetValueCoreAsync(key, cancellationToken), cacheOptions))!;
    }

    public async ValueTask<IEnumerable<TData>> GetBriefAllAsync(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync(GetTableBriefKey(), async (_) =>
        {
            return await client.GetFromJsonAsync<List<TData>>($"table/{TableName}/brief", cancellationToken);
        }, cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, TData>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync(GetTableAllKey(), async (_) =>
        {
            return await client.GetFromJsonAsync<Dictionary<string, TData>>($"table/{TableName}/all", cancellationToken);
        }, cacheOptions))!;
    }

    public async ValueTask<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        return (await GetKeysAsync(cancellationToken)).Contains(key);
    }
}
