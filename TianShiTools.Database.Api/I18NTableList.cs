using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api;

public class I18NTableList(IEnumerable<II18N> i18NTables)
{
    private readonly Dictionary<string, II18N> _tableMap = i18NTables
        .ToDictionary(t => t.Locale, t => t);
    
    public IEnumerable<string> TableNames => _tableMap.Keys;
    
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
}