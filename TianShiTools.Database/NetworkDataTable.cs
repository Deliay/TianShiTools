using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database;

public interface INetworkDataTable
{
    string GetTableName();
    
    public ValueTask<HashSet<string>> GetKeysAsync(CancellationToken cancellationToken = default);
    
    public ValueTask<object?> GetValueAsync(string key, CancellationToken cancellationToken = default);
}

public sealed class NetworkDataTable<TTable, TData>(HttpClient client, IMemoryCache cache, INetworkStorage storage)
    : NetworkDataTable<TData>(client, cache, storage)
    where TTable : DataTable<TTable, TData>
{
    public override string GetTableName()
    {
        return typeof(TTable).Name;
    }
}

public class NetworkDataTable<TData>(HttpClient client, IMemoryCache cache, INetworkStorage storage) : INetworkDataTable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, SemaphoreSlim> _locks = [];

    private async ValueTask<SemaphoreSlim> GetKeyLockAsync(string key)
    {
        await _lock.WaitAsync();
        try
        {
            if (!_locks.TryGetValue(key, out var keyLock))
            {
                keyLock = new SemaphoreSlim(1, 1);
                _locks[key] = keyLock;
            }
            return keyLock;
        }
        finally
        {
            _lock.Release();
        }
    }
    protected virtual string GetTableBriefKey()
    {
        return $"{GetTableCacheKey()}_brief";
    }
    protected virtual string GetTableAllKey()
    {
        return $"{GetTableCacheKey()}_all";
    }

    
    public virtual string GetTableName()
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
        var path = GetTableKeyPath(key);
        if (await storage.ContainsKeyAsync(path, cancellationToken))
        {
            return await storage.GetAsync<TData>(path, cancellationToken);
        }

        var result = await client.GetFromJsonAsync<TData>(path, cancellationToken);
        if (result is not null)
        {
            await storage.PutAsync(path, result, cancellationToken);
        }
        return result;
    }

    private readonly MemoryCacheEntryOptions _cacheOptions = new()
    {
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };
    
    public virtual async ValueTask<HashSet<string>> GetKeysAsync(CancellationToken cancellationToken = default)
    {
        var cacheKey = GetTableCacheKey();
        var keyLock = await GetKeyLockAsync(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (await storage.ContainsKeyAsync(cacheKey, cancellationToken))
            {
                return await storage.GetAsync<HashSet<string>>(cacheKey, cancellationToken) ?? [];
            }

            return await cache.GetOrCreateAsync(cacheKey, async (_) =>
            {
                var result = await client.GetFromJsonAsync<HashSet<string>>(GetTablePath(), cancellationToken)
                    ?? [];
                await storage.PutAsync(cacheKey, result, cancellationToken);
                return result;
            }, _cacheOptions) ?? [];
        }
        finally
        {
            keyLock.Release();
        }
    }

    async ValueTask<object?> INetworkDataTable.GetValueAsync(string key, CancellationToken cancellationToken)
    {
        return await this.GetValueAsync(key, cancellationToken);
    }

    public new async ValueTask<TData> GetValueAsync(string key, CancellationToken cancellationToken = default)
    {
        var cacheKey = GetTableItemCacheKey(key);
        var keyLock = await GetKeyLockAsync(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            return (await cache.GetOrCreateAsync(cacheKey,
                async (_) => await GetValueCoreAsync(key, cancellationToken), _cacheOptions))!;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public async ValueTask<IEnumerable<TData>> GetBriefAllAsync(CancellationToken cancellationToken = default)
    {
        var cacheKey = GetTableBriefKey();
        var keyLock = await GetKeyLockAsync(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (await storage.ContainsKeyAsync(cacheKey, cancellationToken))
            {
                return await storage.GetAsync<List<TData>>(cacheKey, cancellationToken) ?? [];
            }

            return (await cache.GetOrCreateAsync(cacheKey, async (_) =>
            {
                var result = await client.GetFromJsonAsync<List<TData>>($"table/{TableName}/brief", cancellationToken);
                if (result is not null)
                {
                    await storage.PutAsync(cacheKey, result, cancellationToken);
                }
                return result;
            }, _cacheOptions))!;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public async ValueTask PreCache(bool brief = false, CancellationToken cancellationToken = default)
    {
        var cacheKey = "pre-cache-" + GetTableName();
        if (await storage.ContainsKeyAsync(cacheKey, cancellationToken)) return;

        if (brief)
        {
            await GetBriefAllAsync(cancellationToken);
        }
        
        var items = await GetAllAsync(cancellationToken);

        foreach (var keyValuePair in items)
        {
            var pathKey = GetTableKeyPath(keyValuePair.Key);
            await storage.PutAsync(pathKey, keyValuePair.Value, cancellationToken);
        }
        await storage.PutAsync(cacheKey, true, cancellationToken);
    }

    public async ValueTask<IReadOnlyDictionary<string, TData>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var cacheKey = GetTableAllKey();
        var keyLock = await GetKeyLockAsync(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (await storage.ContainsKeyAsync(cacheKey, cancellationToken))
            {
                return await storage.GetAsync<Dictionary<string, TData>>(cacheKey, cancellationToken) ?? new Dictionary<string, TData>();
            }

            return (await cache.GetOrCreateAsync(cacheKey, async (_) =>
            {
                var result = await client.GetFromJsonAsync<Dictionary<string, TData>>($"table/{TableName}/all", cancellationToken);
                await storage.PutAsync(cacheKey, result, cancellationToken);
                return result;
            }, _cacheOptions))!;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public async ValueTask<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        return (await GetKeysAsync(cancellationToken)).Contains(key);
    }
}
