using System.Text.Json;
using TianShiTools.Database;

namespace TianShiTools.Web.WebAssembly.Services;

public class GenericNetworkTable(IEnumerable<INetworkDataTable> tables)
{
    private readonly IReadOnlyDictionary<string, INetworkDataTable> _tableMap = tables
        .ToDictionary(k => k.GetTableName(), v => v);
    
    public IEnumerable<string> AllTables => _tableMap.Keys;
    
    public ValueTask<HashSet<string>> GetTableKeysAsync(string table, CancellationToken cancellationToken = default)
        => _tableMap[table].GetKeysAsync(cancellationToken);

    public async ValueTask<JsonDocument> GetTableValueJsonAsync(string table, string key,
        CancellationToken cancellationToken = default)
        => JsonSerializer.SerializeToDocument(await _tableMap[table].GetValueAsync(key, cancellationToken));
}
