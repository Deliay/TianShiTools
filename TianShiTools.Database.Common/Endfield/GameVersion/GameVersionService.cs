using System.Buffers;
using System.Buffers.Text;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace TianShiTools.Database.Common.Endfield.GameVersion;

public class GameVersionService(IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "GameVersion";
    private const string GameLatestUrl = "https://launcher.hypergryph.com/api/game/get_latest?sub_channel=1&platform=Windows&channel=1&appcode=6LL0KJuqHBVz33WK&source=game";
    private const string LatestResourceBaseUrl = "https://launcher.hypergryph.com/api/game/get_latest_resources?platform=Windows";
    private const string NetworkConfigUrl = "https://game-config.hypergryph.com/api/remote_config/v2/3/prod-obt/default/default/network_config";
    private const string GameConfigUrl = "https://game-config.hypergryph.com/api/remote_config/v2/3/prod-obt/default/Windows/game_config";
    private const string EndfieldRcKeyB64Oversea = "cZm86UfDp/kgJ3agKx+HZA==";
    private const string EndfieldRcKeyB64Cn = "Wgxugl5qVirx7r3km6nXtA==";
    private static readonly byte[] RcKeyCn = Convert.FromBase64String(EndfieldRcKeyB64Cn);
    private static readonly byte[] AesKey =
        Convert.FromHexString("C0F30E1CE763BBC21CC355A34303AC50399444BFF68C4A22AF398C0A166EE143");

    private static readonly byte[] AesIv = Convert.FromHexString("33467861192750649501937264608400");

    private HttpClient CreateClient() => httpClientFactory.CreateClient(HttpClientName);

    public async ValueTask<EndfieldLatestData> GetGameLatestDataAsync(CancellationToken cancellationToken = default)
    {
        return await CreateClient().GetFromJsonAsync<EndfieldLatestData>(GameLatestUrl, cancellationToken);
    }

    public async ValueTask<EndfieldU8ExtraConfig> GetExtraConfigCoreAsync(EndfieldLatestData endfieldLatestData,
        CancellationToken cancellationToken = default)
    {
        var url = $"{endfieldLatestData.pkg.file_path}/U8Data/config/u8ExtraConfig.bin";
        var data = await CreateClient().GetByteArrayAsync(url, cancellationToken);

        var plainBuffer = ArrayPool<byte>.Shared.Rent(data.Length);
        try
        {
            using var aes = Aes.Create();
            aes.Key = AesKey;
            var written = aes.DecryptCbc(data, AesIv, plainBuffer);
            return JsonSerializer.Deserialize<EndfieldU8ExtraConfig>(plainBuffer.AsSpan(0, written));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(plainBuffer);
        }
    }

    public async ValueTask<EndfieldLatestResources> GetLatestResourcesAsync(
        EndfieldLatestData endfieldLatestData,
        EndfieldU8ExtraConfig extraConfig,
        CancellationToken cancellationToken = default)
    {
        var mainVer = endfieldLatestData.version[..3];
        var query = $"&appcode={extraConfig.appCode}" +
                    $"&rand_str={extraConfig.randStr}" +
                    $"&game_version={mainVer}";
        var baseUrl = $"{LatestResourceBaseUrl}{query}";

        var client = CreateClient();
        var semi = long.Parse(endfieldLatestData.version.AsSpan(4));
        for (var i = 0; i < 2; i++)
        {
            try
            {
                var url = $"{baseUrl}&version={mainVer}.{semi - i}";
                return await client.GetFromJsonAsync<EndfieldLatestResources>(url, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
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
        var endfieldLatestData = await GetGameLatestDataAsync(cancellationToken);
        var extraConfig = await GetExtraConfigCoreAsync(endfieldLatestData, cancellationToken);
        var latest = await GetLatestResourcesAsync(endfieldLatestData, extraConfig, cancellationToken);

        return latest.res_version;
    }

    private static T DecryptRcContentAndDeserialize<T>(ReadOnlySpan<byte> raw)
    {
        var maxDecoded = Base64.GetMaxDecodedFromUtf8Length(raw.Length);
        var decodedBuf = ArrayPool<byte>.Shared.Rent(maxDecoded);
        var plainBuf = ArrayPool<byte>.Shared.Rent(maxDecoded);
        try
        {
            if (Base64.DecodeFromUtf8(raw, decodedBuf, out _, out var decodedLen) != OperationStatus.Done || decodedLen < 16)
                throw new FormatException("Invalid Base64 RC content.");

            var iv = decodedBuf.AsSpan(0, 16);
            var cipher = decodedBuf.AsSpan(16, decodedLen - 16);

            using var aes = Aes.Create();
            aes.Key = RcKeyCn;
            var written = aes.DecryptCbc(cipher, iv, plainBuf);
            return JsonSerializer.Deserialize<T>(plainBuf.AsSpan(0, written))!;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(decodedBuf);
            ArrayPool<byte>.Shared.Return(plainBuf);
        }
    }

    public async ValueTask<EndfieldNetworkConfig> GetNetworkConfigAsync(CancellationToken cancellationToken = default)
    {
        var data = await CreateClient().GetByteArrayAsync(NetworkConfigUrl, cancellationToken);
        return DecryptRcContentAndDeserialize<EndfieldNetworkConfig>(data);
    }

    public async ValueTask<EndfieldGameConfig> GetGameConfigAsync(CancellationToken cancellationToken = default)
    {
        var data = await CreateClient().GetByteArrayAsync(GameConfigUrl, cancellationToken);
        return DecryptRcContentAndDeserialize<EndfieldGameConfig>(data);
    }
}
