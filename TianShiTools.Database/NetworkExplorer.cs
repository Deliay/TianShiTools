using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database;

public class NetworkExplorer(HttpClient client, IMemoryCache cache)
{
    private Dictionary<string, List<string>> _trees = [];
    private Dictionary<string, List<string>> _files = [];

    public IAsyncEnumerable<string> GetTreeAsync(string folder, CancellationToken cancellationToken = default)
    {
        return client.GetFromJsonAsAsyncEnumerable<string>($"vfs/Bundle/tree/{folder}", cancellationToken)!;
    }

    public IAsyncEnumerable<string> GetFilesAsync(string folder, CancellationToken cancellationToken = default)
    {
        return client.GetFromJsonAsAsyncEnumerable<string>($"vfs/Bundle/files/{folder}", cancellationToken)!;
    }

    public string GetFileUrl(string filePath)
    {
        return new Uri(client.BaseAddress!, $"vfs/Bundle/file/{filePath}").ToString();
    }
}
