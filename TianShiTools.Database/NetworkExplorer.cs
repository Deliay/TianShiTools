using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database;

/// <summary>
/// 提供网络文件系统的浏览功能，支持获取目录树、文件列表及文件URL
/// </summary>
/// <param name="client">用于发送HTTP请求的HttpClient实例</param>
/// <param name="cache">内存缓存实例，用于缓存目录树和文件列表</param>
public class NetworkExplorer(HttpClient client, IMemoryCache cache)
{
    private Dictionary<string, List<string>> _trees = [];
    private Dictionary<string, List<string>> _files = [];

    /// <summary>
    /// 异步获取指定目录的目录树结构 （每一项都是全量路径）
    /// </summary>
    /// <param name="folder">要浏览的文件夹路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>目录树中所有条目的集合</returns>
    public async ValueTask<IEnumerable<string>> GetTreeAsync(string folder, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync($"tree_{folder}", async _ =>
        {
            var list = await client.GetFromJsonAsAsyncEnumerable<string>($"vfs/Bundle/tree/{folder}", cancellationToken)
                .Cast<string>()
                .ToListAsync(cancellationToken: cancellationToken);

            return list;
        }))!;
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
        {
            var list = await client.GetFromJsonAsAsyncEnumerable<string>($"vfs/Bundle/files/{folder}", cancellationToken)
                .Cast<string>()
                .ToListAsync(cancellationToken: cancellationToken);

            return list;
        }))!;
    }

    public async ValueTask<HashSet<string>> GetExtractableTypes(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync($"extractable_types", async _ =>
        {
            var list = await client.GetFromJsonAsAsyncEnumerable<string>($"/vfs/extractable_types", cancellationToken)
                .Cast<string>()
                .ToHashSetAsync(cancellationToken: cancellationToken);

            return list;
        }))!;
    }

    public async ValueTask<IEnumerable<string>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync($"search_{query}", async _ =>
        {
            var list = await client.GetFromJsonAsAsyncEnumerable<string>($"vfs/Bundle/search/{query}", cancellationToken)
                .Cast<string>()
                .ToListAsync(cancellationToken: cancellationToken);

            return list;
        }))!;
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
        return (await cache.GetOrCreateAsync("game-version", async _ =>
        {
            return await client.GetStringAsync("/version", cancellationToken);
        }))!;
    }
}
