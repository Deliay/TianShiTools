namespace TianShiTools.Database.Api;

public class DataTableList(IEnumerable<IDataTableInFile> dataTables)
{
    private readonly Dictionary<string, IDataTableInFile> _tableMap = dataTables
        .ToDictionary(t => t.GetType().Name, t => t);
    
    public IEnumerable<string> TableNames => _tableMap.Keys;

    public IEnumerable<object> GetTableValues(string tableName)
    {
        return _tableMap[tableName].Values;
    }
    
    public IEnumerable<string> GetTableKeys(string tableName)
    {
        return _tableMap.TryGetValue(tableName, out var table) ? table.Keys : [];
    }

    public bool HasTable(string tableName)
    {
        return _tableMap.ContainsKey(tableName);
    }

    public object? GetTableValue(string tableName, string key)
    {
        return _tableMap.TryGetValue(tableName, out var table) ? table.GetTableValue(key) : null;
    }
    
    public Dictionary<string, object> GetTableAllData(string tableName)
    {
        return _tableMap[tableName].Keys.Zip(_tableMap[tableName].Values)
            .ToDictionary(k => k.First,  v => v.Second);
    }
}
