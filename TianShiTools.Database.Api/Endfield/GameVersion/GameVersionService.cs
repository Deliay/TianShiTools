using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TianShiTools.Database.Api.Endfield.GameVersion;

public class GameVersionService(IMemoryCache cache)
{
    private const string GameLatestUrl = "https://launcher.hypergryph.com/api/game/get_latest?sub_channel=1&platform=Windows&channel=1&appcode=6LL0KJuqHBVz33WK&source=game";
    private const string LatestResourceBaseUrl = $"https://launcher.hypergryph.com/api/game/get_latest_resources?platform=Windows";
    private const string NetworkConfigUrl = "https://game-config.hypergryph.com/api/remote_config/v2/3/prod-obt/default/default/network_config";
    private const string GameConfigUrl = "https://game-config.hypergryph.com/api/remote_config/v2/3/prod-obt/default/Windows/game_config";
    private const string EndfieldRcKeyB64Oversea = "cZm86UfDp/kgJ3agKx+HZA==";
    private const string EndfieldRcKeyB64Cn = "Wgxugl5qVirx7r3km6nXtA==";
    private static readonly byte[] RcKeyCn = Convert.FromBase64String(EndfieldRcKeyB64Cn);
    private static readonly byte[] AesKey =
        Convert.FromHexString("C0F30E1CE763BBC21CC355A34303AC50399444BFF68C4A22AF398C0A166EE143");
    
    private static readonly byte[] AesIv = Convert.FromHexString("33467861192750649501937264608400");
    
    private readonly HttpClient _client = new();

    private async ValueTask<EndfieldLatestData> GetGameLatestDataAsync(CancellationToken cancellationToken = default)
    {
        return await _client.GetFromJsonAsync<EndfieldLatestData>(GameLatestUrl, cancellationToken);
    }

    private async ValueTask<EndfieldU8ExtraConfig> GetExtraConfigCoreAsync(EndfieldLatestData endfieldLatestData,
        CancellationToken cancellationToken = default)
    {
        var url = $"{endfieldLatestData.pkg.file_path}/U8Data/config/u8ExtraConfig.bin";
        var data = await _client.GetByteArrayAsync(url, cancellationToken);
        
        using var aes = Aes.Create();
        aes.Key = AesKey;
        return JsonSerializer.Deserialize<EndfieldU8ExtraConfig>(aes.DecryptCbc(data, AesIv));
    }
    
    private async ValueTask<EndfieldLatestResources> GetLatestResourcesAsync(
        EndfieldLatestData endfieldLatestData,
        EndfieldU8ExtraConfig extraConfig,
        CancellationToken cancellationToken = default)
    {
        var mainVer = endfieldLatestData.version[..3];
        var query = $"&appcode={extraConfig.appCode}" +
                    $"&rand_str={extraConfig.randStr}" +
                    $"&game_version={mainVer}";
        var baseUrl = $"{LatestResourceBaseUrl}{query}";

        var semi = long.Parse(endfieldLatestData.version[4..]);
        for (var i = 0; i < 2; i++)
        {
            try
            {
                var url = $"{baseUrl}&version={mainVer}.{semi - i}";
                return await _client.GetFromJsonAsync<EndfieldLatestResources>(url, cancellationToken);
            }
            catch
            {
                // ignored
            }
        }

        throw new InvalidOperationException("Can't get version from game server");
    }
    
    public async ValueTask<string> GetGameVersionAsync(CancellationToken cancellationToken = default)
    {
        return (await cache.GetOrCreateAsync("game_version", async (e) =>
        {
            var endfieldLatestData = await GetGameLatestDataAsync(cancellationToken);
            var extraConfig = await GetExtraConfigCoreAsync(endfieldLatestData, cancellationToken);
            var latest = await GetLatestResourcesAsync(endfieldLatestData, extraConfig, cancellationToken);

            return latest.res_version;
        }, new MemoryCacheEntryOptions()
        {
            Priority = CacheItemPriority.NeverRemove,
            AbsoluteExpiration = DateTimeOffset.MaxValue,
        }))!;
    }

    private static byte[] DecryptRcContent(byte[] data)
    {
        var iv = data[..16];
        var cipher = data[16..];
        
        using var aes = Aes.Create();
        aes.Key = RcKeyCn;
        return aes.DecryptCbc(cipher, iv);
    }

    private async ValueTask<EndfieldNetworkConfig> GetNetworkConfigAsync(CancellationToken cancellationToken = default)
    {
        var data = await _client.GetByteArrayAsync(NetworkConfigUrl, cancellationToken);
        return JsonSerializer.Deserialize<EndfieldNetworkConfig>(DecryptRcContent(data));
    }

    private async ValueTask<EndfieldGameConfig> GetGameConfigAsync(CancellationToken cancellationToken = default)
    {
        var data = await _client.GetByteArrayAsync(GameConfigUrl, cancellationToken);
        return JsonSerializer.Deserialize<EndfieldGameConfig>(DecryptRcContent(data));
    }
}
