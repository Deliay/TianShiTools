using System.Text.Json;
using System.Text.RegularExpressions;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api;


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
            regex = new Regex(criteria, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, RegexTimeout);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException("Invalid regular expression pattern.");
        }

        var matchedIds = SearchI18NTables(regex);
        return matchedIds.Count == 0 ? [] : SearchDataTables(matchedIds, tables);
    }

    private HashSet<long> SearchI18NTables(Regex regex)
    {
        var matchedIds = new HashSet<long>();
        foreach (var locale in i18N.TableNames)
        {
            foreach (var key in i18N.GetTableKeys(locale))
            {
                var value = i18N.GetTableValue(locale, key);
                if (value?.ToString() is not { } text || !regex.IsMatch(text)) continue;
                
                var id = long.Parse(key);
                matchedIds.Add(id);
            }
        }
        return matchedIds;
    }

    private static string ExtractSnippet(string text, Regex regex, int maxLength = 100)
    {
        return text;
    }

    private IEnumerable<I18nAnalysisResult> SearchDataTables(HashSet<long> matchedIds, IReadOnlySet<string>? tables = null)
    {
        var results = new List<I18nAnalysisResult>();
        var tableNames = tables?.Any() == true ? tables : factory.AllTableNames;

        foreach (var tableName in tableNames)
        {
            if (!factory.TryExtractRawValue(tableName, out var rawJson))
                continue;

            SearchI18NRefsInJson(rawJson, tableName, matchedIds, results);
        }

        return results;
    }

    private static void SearchI18NRefsInJson(string json, string tableName,
        HashSet<long> matchedIds, List<I18nAnalysisResult> results)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            SearchInElement(property.Value, $"$.{property.Name}",
                tableName, property.Name, matchedIds, results);
        }
    }

    private static void SearchInElement(JsonElement element, string currentPath,
        string tableName, string rowKey, HashSet<long> matchedIds,
        List<I18nAnalysisResult> results)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("id", out var idProp) &&
                    idProp.ValueKind == JsonValueKind.Number)
                {
                    var id = idProp.GetInt64();
                    if (matchedIds.TryGetValue(id, out var targetId))
                        results.Add(new I18nAnalysisResult(tableName, rowKey, currentPath, targetId));
                }
                foreach (var prop in element.EnumerateObject())
                {
                    SearchInElement(prop.Value, $"{currentPath}.{prop.Name}",
                        tableName, rowKey, matchedIds, results);
                }
                break;

            case JsonValueKind.Array:
                for (var i = 0; i < element.GetArrayLength(); i++)
                {
                    SearchInElement(element[i], $"{currentPath}[{i}]",
                        tableName, rowKey, matchedIds, results);
                }
                break;
        }
    }
}
