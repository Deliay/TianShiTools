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
    public bool TryGetValue(string tableName, [NotNullWhen(true)]out IDataTableInFile? table)
    {
        var block = vfs[EVFSBlockType.Table];
        var result = block.TryGetFile($"Data/TableCfg/{tableName}.bytes", out var vfsFile);
        table = cache.GetOrCreate($"generic_table_{tableName}", (_) =>
        {
            using var rawStream = block.OpenVfsFulfilledStream(vfsFile);
            using var br = new BinaryReader(rawStream);
            var dataTableStr = SparkBufferDumper.Decrypt(br);
            return GenericTable.LoadFromString(dataTableStr);
        });
        return result;
    }

    public bool ContainsKey(string tableName)
    {
        var block = vfs[EVFSBlockType.Table];
        return block.ContainsKey($"Data/TableCfg/{tableName}.bytes");
    }
}