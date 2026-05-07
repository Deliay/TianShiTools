using TianShiTools.Database;

namespace TianShiTools.Web.WebAssembly.Services;

public class GameVersionService(
    IndexedDbNetworkStorage storage,
    NetworkExplorer explorer)
{
    public async Task CheckAndUpdateGameVersionAsync()
    {
        var currentVersion = await explorer.GetGameVersion();
        var storedVersion = await storage.GetStoredGameVersionAsync();

        if (storedVersion != currentVersion)
        {
            await storage.ClearAsync();
            await storage.SetStoredGameVersionAsync(currentVersion);
        }
    }
}