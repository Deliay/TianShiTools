using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database;

public class NetworkExplorer(HttpClient client, IMemoryCache cache)
{
    private Dictionary<string, List<string>> _trees = [];
    private Dictionary<string, List<string>> _files = [];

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

    public string GetFileUrl(string filePath)
    {
        return new Uri(client.BaseAddress!, $"vfs/Bundle/file/{filePath}").ToString();
    }
}
