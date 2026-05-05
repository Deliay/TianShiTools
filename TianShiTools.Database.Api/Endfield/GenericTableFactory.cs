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
    private readonly MemoryCacheEntryOptions _cacheEntryOptions = new()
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
        var block = vfs[EVFSBlockType.Table];
        var result = block.TryGetFile($"Data/TableCfg/{tableName}.bytes", out var vfsFile);
        if (!result)
        {
            table = null;
        }
        else
        {
            table = cache.GetOrCreate($"generic_table_{tableName}", (_) =>
            {
                using var rawStream = block.OpenVfsFulfilledStream(vfsFile);
                using var br = new BinaryReader(rawStream);
                var dataTableStr = SparkBufferDumper.Decrypt(br);
                return GenericTable.LoadFromString(dataTableStr);
            }, _cacheEntryOptions);
        }

        return result;
    }

    public IEnumerable<string> AllTableNames => cache.GetOrCreate("vfs_table_names_cache", (_) =>
    {
        var block = vfs[EVFSBlockType.Table];
        return block.Files.Select((f) => Path.GetFileNameWithoutExtension(f)).ToList();
    }) ?? [];

    public bool ContainsKey(string tableName)
    {
        var block = vfs[EVFSBlockType.Table];
        return block.ContainsKey($"Data/TableCfg/{tableName}.bytes");
    }
}