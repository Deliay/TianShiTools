using TianShiTools.Database.Api.Endfield;

namespace TianShiTools.Database.Api;

public class TableManager(GenericTableFactory genericFactory, IEnumerable<IDataTableInFile> dataTables)
{
    private readonly Dictionary<string, IDataTableInFile> _tableMap = dataTables
        .ToDictionary(t => t.GetType().Name, t => t);
    
    public IEnumerable<string> TableNames => _tableMap.Keys;

    public IEnumerable<object> GetTableValues(string tableName)
    {
        if (_tableMap.TryGetValue(tableName, out var table)) return table.Values;
        if (genericFactory.TryGetValue(tableName, out var generic)) return generic.Values;
        throw new FileNotFoundException();
    }
    
    public IEnumerable<string> GetTableKeys(string tableName)
    {
        if (_tableMap.TryGetValue(tableName, out var table)) return table.Keys;
        if (genericFactory.TryGetValue(tableName, out var generic)) return generic.Keys;
        return [];
    }

    public bool HasTable(string tableName)
    {
        return _tableMap.ContainsKey(tableName) || genericFactory.ContainsKey(tableName);
    }

    public object? GetTableValue(string tableName, string key)
    {
        if (_tableMap.TryGetValue(tableName, out var table)) return table.GetTableValue(key);
        if (genericFactory.TryGetValue(tableName, out var generic)) return generic.GetTableValue(key);
        return null;
    }
    
    public Dictionary<string, object> GetTableAllData(string tableName)
    {
        var table = _tableMap.TryGetValue(tableName, out var value) ? value 
            : genericFactory.TryGetValue(tableName, out var generic) ? generic
            : throw new FileNotFoundException();

        return table.Keys.Zip(_tableMap[tableName].Values)
            .ToDictionary(k => k.First,  v => v.Second);
    }
}
