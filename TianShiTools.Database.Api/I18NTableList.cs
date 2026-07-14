using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api;

public class I18NTableList(IEnumerable<II18N> locales)
{
    private readonly Dictionary<string, II18N> _tableMap = locales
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

    public string? GetText(string tableName, I18nRef key)
    {
        return _tableMap.TryGetValue(tableName, out var table) && table.TryGetValue(key.id, out var value)
            ? value
            : null;
    }
}