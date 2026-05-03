using System.Text.Json;
using System.Text.RegularExpressions;
using TianShiTools.Database.Api.Endfield;

namespace TianShiTools.Database.Api;

public record I18nAnalysisResult(string Table, string Key, string Path);

public class I18nSearchService(I18NTableList i18N, GenericTableFactory factory)
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(5);

    public IEnumerable<I18nAnalysisResult> Search(string criteria, IReadOnlySet<string>? tables = null)
    {
        if (string.IsNullOrWhiteSpace(criteria))
            return [];

        Regex regex;
        try
        {
            regex = new(criteria, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, RegexTimeout);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException("Invalid regular expression pattern.");
        }

        var matchedIds = SearchI18NTables(regex);
        if (matchedIds.Count == 0)
            return [];

        return SearchDataTables(matchedIds, tables);
    }

    private HashSet<long> SearchI18NTables(Regex regex)
    {
        var matchedIds = new HashSet<long>();
        foreach (var locale in i18N.TableNames)
        {
            foreach (var key in i18N.GetTableKeys(locale))
            {
                var value = i18N.GetTableValue(locale, key);
                if (value?.ToString() is { } text && regex.IsMatch(text))
                {
                    matchedIds.Add(long.Parse(key));
                }
            }
        }
        return matchedIds;
    }

    private IEnumerable<I18nAnalysisResult> SearchDataTables(HashSet<long> targetIds, IReadOnlySet<string>? tables = null)
    {
        var results = new List<I18nAnalysisResult>();
        var tableNames = tables?.Any() == true ? tables : factory.AllTableNames;

        foreach (var tableName in tableNames)
        {
            if (!factory.TryExtractRawValue(tableName, out var rawJson))
                continue;

            SearchI18nRefsInJson(rawJson, tableName, targetIds, results);
        }

        return results;
    }

    private static void SearchI18nRefsInJson(string json, string tableName,
        HashSet<long> targetIds, List<I18nAnalysisResult> results)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            SearchInElement(property.Value, $"$.{property.Name}",
                tableName, property.Name, targetIds, results);
        }
    }

    private static void SearchInElement(JsonElement element, string currentPath,
        string tableName, string rowKey, HashSet<long> targetIds,
        List<I18nAnalysisResult> results)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("id", out var idProp) &&
                    idProp.ValueKind == JsonValueKind.Number)
                {
                    if (targetIds.Contains(idProp.GetInt64()))
                        results.Add(new(tableName, rowKey, currentPath));
                }
                foreach (var prop in element.EnumerateObject())
                {
                    SearchInElement(prop.Value, $"{currentPath}.{prop.Name}",
                        tableName, rowKey, targetIds, results);
                }
                break;

            case JsonValueKind.Array:
                for (int i = 0; i < element.GetArrayLength(); i++)
                {
                    SearchInElement(element[i], $"{currentPath}[{i}]",
                        tableName, rowKey, targetIds, results);
                }
                break;
        }
    }
}
