using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BydTools.VFS;
using BydTools.VFS.SparkBuffer;
using Microsoft.Extensions.Caching.Memory;
using TianShiTools.AssetBundle.Vfs;

namespace TianShiTools.Database.Api.Endfield;

public class GenericTable : DataTable<GenericTable, JsonElement>;

public class GenericTableFactory(VfsDirectory vfs, IMemoryCache cache)
{
    private const int LockStripeCount = 16;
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

    private SemaphoreSlim GetKeyLock(string tableName)
        => _stripedLocks[(uint)StringComparer.Ordinal.GetHashCode(tableName) % LockStripeCount];

    private static readonly MemoryCacheEntryOptions CacheEntryOptions = new()
    {
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };
    
    public bool TryGetValue(string tableName, [NotNullWhen(true)]out IDataTableInFile? table)
    {
        var result = TryGetGenericValue(tableName, out var genericTable);
        table = genericTable;

        return result;
    }

    public bool TryGetGenericValue(string tableName, [NotNullWhen(true)]out GenericTable? table)
    {
        var cacheKey = $"generic_table_{tableName}";
        if (cache.TryGetValue(cacheKey, out table) && table is not null)
        {
            return true;
        }

        var block = vfs[EVFSBlockType.Table];
        if (!block.TryGetFile($"Data/TableCfg/{tableName}.bytes", out var vfsFile))
        {
            table = null;
            return false;
        }

        var keyLock = GetKeyLock(tableName);
        keyLock.Wait();
        try
        {
            if (cache.TryGetValue(cacheKey, out table) && table is not null)
            {
                return true;
            }

            using var rawStream = block.OpenVfsFulfilledStream(vfsFile);
            using var br = new BinaryReader(rawStream);
            var dataTableStr = SparkBuffer.Decrypt(br);
            table = GenericTable.LoadFromString(dataTableStr);
            cache.Set(cacheKey, table, CacheEntryOptions);
            return true;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public async ValueTask<GenericTable?> TryGetGenericValueAsync(string tableName, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"generic_table_{tableName}";
        if (cache.TryGetValue(cacheKey, out GenericTable? cached) && cached is not null)
        {
            return cached;
        }

        var block = vfs[EVFSBlockType.Table];
        if (!block.TryGetFile($"Data/TableCfg/{tableName}.bytes", out var vfsFile))
        {
            return null;
        }

        var keyLock = GetKeyLock(tableName);
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(cacheKey, out cached) && cached is not null)
            {
                return cached;
            }

            var utf8Bytes = await block.ExtractAsSparkBufferUtf8Async(vfsFile, cancellationToken);
            var loaded = GenericTable.LoadFromUtf8(utf8Bytes);
            cache.Set(cacheKey, loaded, CacheEntryOptions);
            return loaded;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public IEnumerable<string> AllTableNames => cache.GetOrCreate("vfs_table_names_cache", (_) =>
    {
        var block = vfs[EVFSBlockType.Table];
        return block.Files.Select(static f => Path.GetFileNameWithoutExtension(f)).ToArray();
    }) ?? [];

    public bool ContainsKey(string tableName)
    {
        var block = vfs[EVFSBlockType.Table];
        return block.ContainsKey($"Data/TableCfg/{tableName}.bytes");
    }
}