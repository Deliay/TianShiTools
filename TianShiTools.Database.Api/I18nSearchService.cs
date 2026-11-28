using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api;


public class I18nSearchService(TableManager table)
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(5);

    private readonly record struct PathSegment(string? PropertyName, int ArrayIndex);

    public IEnumerable<I18nAnalysisResult> Search(string criteria, IReadOnlySet<string>? tables = null, CancellationToken cancellationToken = default)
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

        var matchedIds = SearchI18NTables(regex, cancellationToken);
        return matchedIds.Count == 0 ? [] : SearchDataTables(matchedIds, tables, cancellationToken);
    }

    public async ValueTask<IReadOnlyList<I18nAnalysisResult>> SearchAsync(string criteria, IReadOnlySet<string>? tables = null, CancellationToken cancellationToken = default)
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

        var matchedIds = SearchI18NTables(regex, cancellationToken);
        if (matchedIds.Count == 0) return [];

        var results = new List<I18nAnalysisResult>();
        var tableNames = tables is { Count: > 0 } ? (IEnumerable<string>)tables : table.TableNames;
        var pathStack = new List<PathSegment>(16);
        var pathBuilder = new StringBuilder(128);

        foreach (var tableName in tableNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var genericTable = await table.GenericFactory.TryGetGenericValueAsync(tableName, cancellationToken);
            if (genericTable is null) continue;

            SearchI18NRefsInJson(genericTable, tableName, matchedIds, pathStack, pathBuilder, results);
        }

        return results;
    }

    private HashSet<long> SearchI18NTables(Regex regex, CancellationToken cancellationToken)
    {
        var matchedIds = new HashSet<long>();
        foreach (var i18nTable in table.I18nTables.Tables)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (i18nTable is I18N dict)
            {
                foreach (var (id, text) in dict)
                {
                    if (text is not null && regex.IsMatch(text))
                    {
                        matchedIds.Add(id);
                    }
                }
            }
            else
            {
                foreach (var key in i18nTable.Keys)
                {
                    if (i18nTable.GetTableValue(key)?.ToString() is { } text && regex.IsMatch(text) && long.TryParse(key, out var id))
                    {
                        matchedIds.Add(id);
                    }
                }
            }
        }
        return matchedIds;
    }

    private List<I18nAnalysisResult> SearchDataTables(HashSet<long> matchedIds, IReadOnlySet<string>? tables, CancellationToken cancellationToken)
    {
        var results = new List<I18nAnalysisResult>();
        var tableNames = tables is { Count: > 0 } ? (IEnumerable<string>)tables : table.TableNames;
        var pathStack = new List<PathSegment>(16);
        var pathBuilder = new StringBuilder(128);

        foreach (var tableName in tableNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!table.GenericFactory.TryGetGenericValue(tableName, out var genericTable))
                continue;

            SearchI18NRefsInJson(genericTable, tableName, matchedIds, pathStack, pathBuilder, results);
        }

        return results;
    }

    private static void SearchI18NRefsInJson(
        GenericTable dataTable,
        string tableName,
        HashSet<long> matchedIds,
        List<PathSegment> pathStack,
        StringBuilder pathBuilder,
        List<I18nAnalysisResult> results)
    {
        foreach (var (key, value) in dataTable)
        {
            pathStack.Clear();
            pathStack.Add(new PathSegment(key, -1));
            SearchInElement(value, tableName, matchedIds, pathStack, pathBuilder, results);
        }
    }

    private static string BuildPath(List<PathSegment> pathStack, StringBuilder sb)
    {
        sb.Clear();
        sb.Append('$');
        for (var i = 0; i < pathStack.Count; i++)
        {
            var seg = pathStack[i];
            if (seg.PropertyName is not null)
            {
                sb.Append('.').Append(seg.PropertyName);
            }
            else
            {
                sb.Append('[').Append(seg.ArrayIndex).Append(']');
            }
        }
        return sb.ToString();
    }

    private static void SearchInElement(
        JsonElement element,
        string tableName,
        HashSet<long> matchedIds,
        List<PathSegment> pathStack,
        StringBuilder pathBuilder,
        List<I18nAnalysisResult> results)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("id"u8, out var idProp) &&
                    idProp.ValueKind == JsonValueKind.Number &&
                    idProp.TryGetInt64(out var id) &&
                    matchedIds.Contains(id))
                {
                    results.Add(new I18nAnalysisResult(tableName, BuildPath(pathStack, pathBuilder), id));
                }

                foreach (var prop in element.EnumerateObject())
                {
                    var propKind = prop.Value.ValueKind;
                    if (propKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        pathStack.Add(new PathSegment(prop.Name, -1));
                        SearchInElement(prop.Value, tableName, matchedIds, pathStack, pathBuilder, results);
                        pathStack.RemoveAt(pathStack.Count - 1);
                    }
                }
                break;

            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    var itemKind = item.ValueKind;
                    if (itemKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        pathStack.Add(new PathSegment(null, index));
                        SearchInElement(item, tableName, matchedIds, pathStack, pathBuilder, results);
                        pathStack.RemoveAt(pathStack.Count - 1);
                    }
                    index++;
                }
                break;
        }
    }
}
