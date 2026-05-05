using Microsoft.JSInterop;
using TianShiTools.Database;

namespace TianShiTools.Web.WebAssembly.Services;

public class GameVersionService(
    IndexedDbNetworkStorage storage,
    NetworkExplorer explorer,
    IJSRuntime js)
{
    public async Task CheckAndUpdateGameVersionAsync()
    {
        var currentVersion = await explorer.GetGameVersion();
        var storedVersion = await storage.GetStoredGameVersionAsync();

        if (storedVersion != currentVersion)
        {
            await js.InvokeVoidAsync("globalThis.zidb.clear");
            await storage.SetStoredGameVersionAsync(currentVersion);
        }
    }
}