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
            regex = new(criteria, RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, RegexTimeout);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException("Invalid regular expression pattern.");
        }

        var matchedIdsWithSnippets = SearchI18NTables(regex);
        if (matchedIdsWithSnippets.Count == 0)
            return [];

        return SearchDataTables(matchedIdsWithSnippets, tables);
    }

    private Dictionary<long, string> SearchI18NTables(Regex regex)
    {
        var matchedIdsWithSnippets = new Dictionary<long, string>();
        foreach (var locale in i18N.TableNames)
        {
            foreach (var key in i18N.GetTableKeys(locale))
            {
                var value = i18N.GetTableValue(locale, key);
                if (value?.ToString() is { } text && regex.IsMatch(text))
                {
                    var id = long.Parse(key);
                    if (!matchedIdsWithSnippets.ContainsKey(id))
                    {
                        var snippet = ExtractSnippet(text, regex);
                        matchedIdsWithSnippets[id] = snippet;
                    }
                }
            }
        }
        return matchedIdsWithSnippets;
    }

    private static string ExtractSnippet(string text, Regex regex, int maxLength = 100)
    {
        var match = regex.Match(text);
        if (!match.Success)
            return text.Length > maxLength ? text[..maxLength] + "..." : text;

        var start = Math.Max(0, match.Index - 30);
        var end = Math.Min(text.Length, match.Index + match.Length + 30);
        var snippet = text[start..end];

        if (start > 0) snippet = "..." + snippet;
        if (end < text.Length) snippet = snippet + "...";

        return snippet;
    }

    private IEnumerable<I18nAnalysisResult> SearchDataTables(Dictionary<long, string> matchedIdsWithSnippets, IReadOnlySet<string>? tables = null)
    {
        var results = new List<I18nAnalysisResult>();
        var tableNames = tables?.Any() == true ? tables : factory.AllTableNames;

        foreach (var tableName in tableNames)
        {
            if (!factory.TryExtractRawValue(tableName, out var rawJson))
                continue;

            SearchI18nRefsInJson(rawJson, tableName, matchedIdsWithSnippets, results);
        }

        return results;
    }

    private static void SearchI18nRefsInJson(string json, string tableName,
        Dictionary<long, string> matchedIdsWithSnippets, List<I18nAnalysisResult> results)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            SearchInElement(property.Value, $"$.{property.Name}",
                tableName, property.Name, matchedIdsWithSnippets, results);
        }
    }

    private static void SearchInElement(JsonElement element, string currentPath,
        string tableName, string rowKey, Dictionary<long, string> matchedIdsWithSnippets,
        List<I18nAnalysisResult> results)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("id", out var idProp) &&
                    idProp.ValueKind == JsonValueKind.Number)
                {
                    var id = idProp.GetInt64();
                    if (matchedIdsWithSnippets.TryGetValue(id, out var snippet))
                        results.Add(new(tableName, rowKey, currentPath, snippet));
                }
                foreach (var prop in element.EnumerateObject())
                {
                    SearchInElement(prop.Value, $"{currentPath}.{prop.Name}",
                        tableName, rowKey, matchedIdsWithSnippets, results);
                }
                break;

            case JsonValueKind.Array:
                for (int i = 0; i < element.GetArrayLength(); i++)
                {
                    SearchInElement(element[i], $"{currentPath}[{i}]",
                        tableName, rowKey, matchedIdsWithSnippets, results);
                }
                break;
        }
    }
}
