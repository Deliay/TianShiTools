using Microsoft.Extensions.Caching.Memory;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database;

public class NetworkI18NTable(HttpClient client, IMemoryCache cache) : NetworkDataTable<string>(client, cache)
{
    public string Locale { get; } = "CN";

    protected override string GetTableName()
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
        return await client.GetStringAsync(GetTableKeyPath(key), cancellationToken);
    }
}
