using System.Text.Json;
using System.Text.Json.Serialization;

namespace TianShiTools.Database;

class SerializeDataTable
{
    private static JsonSerializerOptions _serializerOptions = new();
    public static JsonSerializerOptions Options => _serializerOptions;
    static SerializeDataTable()
    {
        _serializerOptions.Converters.Add(new JsonStringEnumConverter());
    }
}


public class DataTable<TSelf, TData> : Dictionary<string, TData>, IDataTableInFile<TSelf>
    where TSelf : DataTable<TSelf, TData>
{
    
    public static async ValueTask<TSelf> LoadFromTableCfgFolder(string dir, CancellationToken cancellationToken = default)
    {
        var path = Path.Join(dir, $"{typeof(TSelf).Name}.json");
        
        if (!File.Exists(path)) throw new FileNotFoundException(path);

        await using var readStream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<TSelf>(
                   readStream,
                   SerializeDataTable.Options,
                   cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException($"{path} includes invalid content!");
    }

    public TData this[int index] => base[$"{index}"];
    public TData this[long index] => base[$"{index}"];
}
