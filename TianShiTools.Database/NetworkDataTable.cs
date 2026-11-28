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
    private const int LockStripeCount = 32;
    private readonly SemaphoreSlim[] _stripedLocks = CreateStripedLocks();

    private static SemaphoreSlim[] CreateStripedLocks()
    {
        var locks = new SemaphoreSlim[LockStripeCount];
        for (var i = 0; i < locks.Length; i++)
        {
            locks[i] = new SemaphoreSlim(1, 1);
        }
        return locks;
    }

    private SemaphoreSlim GetKeyLock(string key)
    {
        var index = (uint)StringComparer.Ordinal.GetHashCode(key) % LockStripeCount;
        return _stripedLocks[index];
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
        if (!typeof(TData).IsValueType)
        {
            var stored = await storage.GetAsync<TData>(path, cancellationToken);
            if (stored is not null)
            {
                return stored;
            }
        }
        else if (await storage.ContainsKeyAsync(path, cancellationToken))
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

    private static readonly MemoryCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };
    
    public virtual async ValueTask<HashSet<string>> GetKeysAsync(CancellationToken cancellationToken = default)
    {
        var cacheKey = GetTableCacheKey();
        if (cache.TryGetValue(cacheKey, out HashSet<string>? cached) && cached is not null)
        {
            return cached;
        }

        var keyLock = GetKeyLock(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(cacheKey, out cached) && cached is not null)
            {
                return cached;
            }

            var stored = await storage.GetAsync<HashSet<string>>(cacheKey, cancellationToken);
            if (stored is not null)
            {
                cache.Set(cacheKey, stored, CacheOptions);
                return stored;
            }

            var result = await client.GetFromJsonAsync<HashSet<string>>(GetTablePath(), cancellationToken)
                ?? [];
            await storage.PutAsync(cacheKey, result, cancellationToken);
            cache.Set(cacheKey, result, CacheOptions);
            return result;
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

    public async ValueTask<TData> GetValueAsync(string key, CancellationToken cancellationToken = default)
    {
        var cacheKey = GetTableItemCacheKey(key);
        if (cache.TryGetValue(cacheKey, out TData? cached) && cached is not null)
        {
            return cached;
        }

        var keyLock = GetKeyLock(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(cacheKey, out cached) && cached is not null)
            {
                return cached;
            }

            var value = await GetValueCoreAsync(key, cancellationToken);
            if (value is not null)
            {
                cache.Set(cacheKey, value, CacheOptions);
            }
            return value!;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public async ValueTask<IEnumerable<TData>> GetBriefAllAsync(CancellationToken cancellationToken = default)
    {
        var cacheKey = GetTableBriefKey();
        if (cache.TryGetValue(cacheKey, out List<TData>? cached) && cached is not null)
        {
            return cached;
        }

        var keyLock = GetKeyLock(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(cacheKey, out cached) && cached is not null)
            {
                return cached;
            }

            var stored = await storage.GetAsync<List<TData>>(cacheKey, cancellationToken);
            if (stored is not null)
            {
                cache.Set(cacheKey, stored, CacheOptions);
                return stored;
            }

            var result = await client.GetFromJsonAsync<List<TData>>($"table/{TableName}/brief", cancellationToken);
            if (result is not null)
            {
                await storage.PutAsync(cacheKey, result, cancellationToken);
                cache.Set(cacheKey, result, CacheOptions);
            }
            return result ?? [];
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
        if (cache.TryGetValue(cacheKey, out Dictionary<string, TData>? cached) && cached is not null)
        {
            return cached;
        }

        var keyLock = GetKeyLock(cacheKey);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(cacheKey, out cached) && cached is not null)
            {
                return cached;
            }

            var stored = await storage.GetAsync<Dictionary<string, TData>>(cacheKey, cancellationToken);
            if (stored is not null)
            {
                cache.Set(cacheKey, stored, CacheOptions);
                return stored;
            }

            var result = await client.GetFromJsonAsync<Dictionary<string, TData>>($"table/{TableName}/all", cancellationToken)
                ?? new Dictionary<string, TData>();
            await storage.PutAsync(cacheKey, result, cancellationToken);
            cache.Set(cacheKey, result, CacheOptions);
            return result;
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
