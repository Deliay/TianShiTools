using Microsoft.Extensions.Caching.Memory;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database;

public sealed class NetworkI18NTable(HttpClient client, IMemoryCache cache, INetworkStorage storage) : NetworkDataTable<string>(client, cache, storage)
{
    public string Locale { get; } = "CN";

    public override string GetTableName()
    {
        return $"I18nTextTable_{Locale}";
    }

    protected override string GetTableKeyPath(string key)
    {
        return $"/i18n/{Locale}/{key}";
    }

    public async ValueTask<string> GetStringAsync(I18nRef i18n, CancellationToken cancellationToken = default)
    {
        if (i18n.IsEmpty) return "<EMPTY_I18N>";

        return await base.GetValueAsync($"{i18n.id}", cancellationToken);
    }

    protected override async ValueTask<string?> GetValueCoreAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = GetTableKeyPath(key);
        if (await storage.ContainsKeyAsync(path, cancellationToken))
        {
            return await storage.GetAsync<string>(path, cancellationToken);
        }

        var result = await client.GetStringAsync(path, cancellationToken);
        await storage.PutAsync(path, result, cancellationToken);
        return result;
    }
}
