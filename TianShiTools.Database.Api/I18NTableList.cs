using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api;

public class I18NTableList(IEnumerable<II18N> locales)
{
    private readonly FrozenDictionary<string, II18N> _tableMap = locales
        .ToFrozenDictionary(t => t.Locale, t => t, StringComparer.Ordinal);
    
    public IEnumerable<string> TableNames => _tableMap.Keys;

    public IReadOnlyCollection<II18N> Tables => _tableMap.Values;

    public bool TryGetTable(string tableName, [NotNullWhen(true)] out II18N? table)
        => _tableMap.TryGetValue(tableName, out table);
    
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