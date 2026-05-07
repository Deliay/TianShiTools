using System.Text.Json;
using Microsoft.JSInterop;
using TianShiTools.Database;

namespace TianShiTools.Web.WebAssembly.Services;

public class IndexedDbNetworkStorage(IJSRuntime js, NetworkExplorer explorer) : INetworkStorage
{
    
    private string? _prefix;

    private async ValueTask<string> GetPrefixAsync(CancellationToken cancellationToken = default)
    {
        if (_prefix is null)
        {
            _prefix = await explorer.GetGameVersion(cancellationToken);
        }
        return _prefix;
    }

    public async ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        var prefixedKey = await GetPrefixAsync(cancellationToken) + "/" + key;
        var json = await js.InvokeAsync<string?>("globalThis.zidb.getItem", prefixedKey);
        if (json is null) return default;
        return JsonSerializer.Deserialize<T>(json);
    }

    public async ValueTask<HashSet<string>> GetKeysAsync(string category, CancellationToken cancellationToken = default)
    {
        var prefix = await GetPrefixAsync(cancellationToken) + "/" + category + "/";
        var keys = await js.InvokeAsync<string[]>("globalThis.zidb.getAllKeys", prefix);
        var result = new HashSet<string>();
        foreach (var key in keys)
        {
            if (key.StartsWith(prefix))
            {
                result.Add(key.Substring(prefix.Length));
            }
        }
        return result;
    }

    public async ValueTask PutAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        var prefixedKey = await GetPrefixAsync(cancellationToken) + "/" + key;
        var json = JsonSerializer.Serialize(value);
        await js.InvokeVoidAsync("globalThis.zidb.setItem", prefixedKey, json);
    }

    public async ValueTask<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        var prefixedKey = await GetPrefixAsync(cancellationToken) + "/" + key;
        var result = await js.InvokeAsync<string?>("globalThis.zidb.getItem", prefixedKey);
        return result is not null;
    }

    public async ValueTask<string?> GetStoredGameVersionAsync()
    {
        var json = await js.InvokeAsync<string?>("globalThis.zidb.getItem", "_game_version");
        return json is null ? null : JsonSerializer.Deserialize<string>(json);
    }

    public async ValueTask SetStoredGameVersionAsync(string version)
    {
        var json = JsonSerializer.Serialize(version);
        await js.InvokeVoidAsync("globalThis.zidb.setItem", "_game_version", json);
    }

    public async ValueTask ClearAsync()
    {
        await js.InvokeVoidAsync("globalThis.zidb.clear");
    }
}