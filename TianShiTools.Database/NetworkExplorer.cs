using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database;

/// <summary>
/// 提供网络文件系统的浏览功能，支持获取目录树、文件列表及文件URL
/// </summary>
/// <param name="client">用于发送HTTP请求的HttpClient实例</param>
/// <param name="cache">内存缓存实例，用于缓存目录树和文件列表</param>
public class NetworkExplorer(HttpClient client, IMemoryCache cache)
{
    private static readonly MemoryCacheEntryOptions Options = new()
    {
        Priority = CacheItemPriority.NeverRemove,
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };
    
    /// <summary>
    /// 异步获取指定目录的目录树结构 （每一项都是全量路径）
    /// </summary>
    /// <param name="folder">要浏览的文件夹路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>目录树中所有条目的集合</returns>
    public async ValueTask<IEnumerable<string>> GetTreeAsync(string folder, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync($"tree_{folder}", async _ =>
            await client.GetFromJsonAsync<List<string>>($"vfs/Bundle/tree/{folder}", cancellationToken) ?? [], Options))!;
    }

    /// <summary>
    /// 异步获取指定目录下的所有文件列表 （每一项都是全量路径）
    /// </summary>
    /// <param name="folder">要浏览的文件夹路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文件夹中所有文件路径的集合</returns>
    public async ValueTask<IEnumerable<string>> GetFilesAsync(string folder, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync($"files_{folder}", async _ =>
            await client.GetFromJsonAsync<List<string>>($"vfs/Bundle/files/{folder}", cancellationToken) ?? [], Options))!;
    }

    public async ValueTask<HashSet<string>> GetExtractableTypes(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync("extractable_types", async _ =>
            await client.GetFromJsonAsync<HashSet<string>>("/vfs/extractable_types", cancellationToken) ?? [], Options))!;
    }

    public async ValueTask<IEnumerable<string>> SearchAsync(string query, string? suffix = null, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync($"search_{query}_{suffix}", async _ =>
        {
            var q = suffix is null ? "" : $"?suffix={suffix}";
            return await client.GetFromJsonAsync<List<string>>($"vfs/Bundle/search/{query}{q}", cancellationToken) ?? [];
        }, Options))!;
    }
    
    /// <summary>
    /// 获取指定文件的完整下载URL
    /// </summary>
    /// <param name="filePath">文件的相对路径</param>
    /// <returns>文件的完整HTTP URL</returns>
    public string GetFileUrl(string filePath)
    {
        return new Uri(client.BaseAddress!, $"vfs/Bundle/file/{filePath}").ToString();
    }

    public async ValueTask<string> GetGameVersion(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync("game-version",
            async _ => await client.GetStringAsync("/version", cancellationToken), Options))!;
    }

    public async ValueTask<IEnumerable<I18nAnalysisResult>> SearchI18n(string regex, HashSet<string> tables,
        CancellationToken cancellationToken = default)
    {
        if (tables.Count == 0) throw new ArgumentNullException(nameof(tables));
        var tablesStr = string.Join(',', tables);

        return (await cache.GetOrCreateAsync($"i18n-search-v2-{regex}-{tablesStr}", async _ =>
        {
            var url = $"/i18n/search/{tablesStr}/{regex}";
            return await client.GetFromJsonAsync<List<I18nAnalysisResult>>(url, cancellationToken) ?? [];
        }, Options))!;
    }

    public async ValueTask<IEnumerable<string>> GetI18nTableNames(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync("i18n-table-names", async _ =>
            await client.GetFromJsonAsync<List<string>>("/i18n", cancellationToken) ?? [], Options))!;
    }

    public async ValueTask<IReadOnlySet<string>> GetTableNames(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync("table-names", async _ =>
        {
            var files = await client.GetFromJsonAsync<List<string>>("/vfs/Table", cancellationToken);
            if (files is null || files.Count == 0) return new HashSet<string>();
            var set = new HashSet<string>(files.Count);
            foreach (var f in files)
            {
                if (Path.GetFileNameWithoutExtension(f) is { } name) set.Add(name);
            }
            return set;
        }, Options))!;
    }
}
