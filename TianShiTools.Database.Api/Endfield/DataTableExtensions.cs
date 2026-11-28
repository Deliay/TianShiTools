using System.Collections.Concurrent;
using System.Text.Json;
using BydTools.VFS;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Endfield.Data;
using TianShiTools.Database.Endfield.Extensions;

namespace TianShiTools.Database.Api.Endfield;

public static partial class DataTableExtensions
{
    private static object LoadDataTable(Type type, IServiceProvider sp, string? targetFileName = null)
    {
        var logger = sp.GetRequiredService<ILogger<VfsDirectory>>();
        var vfsDir = sp.GetRequiredService<VfsDirectory>();
        var vfsBlock = vfsDir[EVFSBlockType.Table];
        var fileName = $"Data/TableCfg/{targetFileName ?? type.Name}.bytes";
        if (!vfsBlock.TryGetFile(fileName, out var vfsFile))
            throw new FileNotFoundException($"{fileName} not found in VFS");

        LogStartingLoadingSparkBufferFilename(logger, fileName);
        return type.LoadDataTableFromString(vfsBlock.ExtractAsSparkBuffer(vfsFile));
    }

    extension(VfsDirectory vfsDir)
    {
        public IEnumerable<II18N> InitializeAllLanguageTable()
        {
            var vfsBlock = vfsDir[EVFSBlockType.Table];

            ConcurrentBag<II18N> bag = [];

            Parallel.ForEach(vfsBlock.Files.Where(f => f.StartsWith("Data/TableCfg/I18nTextTable_", StringComparison.Ordinal)), (path) =>
            {
                if (!vfsBlock.TryGetFile(path, out var vfsFile))
                    throw new FileNotFoundException($"{path} not found in VFS");

                bag.Add(I18N.LoadFromString(path, vfsBlock.ExtractAsSparkBuffer(vfsFile)));
            });

            return bag.OrderBy(c => c.Locale);
        }

        public async Task<IReadOnlyList<II18N>> InitializeAllLanguageTableAsync(CancellationToken cancellationToken = default)
        {
            var vfsBlock = vfsDir[EVFSBlockType.Table];
            var i18nFiles = vfsBlock.Files
                .Where(static f => f.StartsWith("Data/TableCfg/I18nTextTable_", StringComparison.Ordinal))
                .ToArray();

            var bag = new ConcurrentBag<II18N>();
            await Parallel.ForEachAsync(i18nFiles, cancellationToken, async (path, ct) =>
            {
                if (!vfsBlock.TryGetFile(path, out var vfsFile))
                    throw new FileNotFoundException($"{path} not found in VFS");

                var utf8Bytes = await vfsBlock.ExtractAsSparkBufferUtf8Async(vfsFile, ct);
                bag.Add(I18N.LoadFromUtf8(path, utf8Bytes));
            });

            var result = bag.ToArray();
            Array.Sort(result, static (a, b) => string.CompareOrdinal(a.Locale, b.Locale));
            return result;
        }
    }
    

    extension(JsonElement jsonElement)
    {
        private bool TryGetI18NRefId(out long id)
        {
            id = 0;
            if (jsonElement.ValueKind != JsonValueKind.Object) return false;

            var hasId = false;
            var hasText = false;
            var count = 0;

            foreach (var prop in jsonElement.EnumerateObject())
            {
                count++;
                if (count > 2) return false;
                if (prop.NameEquals("id"u8) && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt64(out id))
                    hasId = true;
                else if (prop.NameEquals("text"u8) && prop.Value.ValueKind == JsonValueKind.String)
                    hasText = true;
                else
                    return false;
            }

            return hasId && hasText && count == 2;
        }
    }

    private static void CollectI18NRefs(JsonElement jsonElement, II18N localeTable, Dictionary<long, string> result)
    {
        switch (jsonElement.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var element in jsonElement.EnumerateArray())
                {
                    if (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        CollectI18NRefs(element, localeTable, result);
                    }
                }
                break;

            case JsonValueKind.Object:
                if (jsonElement.TryGetI18NRefId(out var id))
                {
                    if (id != 0 && !result.ContainsKey(id))
                    {
                        localeTable.TryGetValue(id, out var text);
                        result[id] = text!;
                    }
                }
                else
                {
                    foreach (var prop in jsonElement.EnumerateObject())
                    {
                        if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                        {
                            CollectI18NRefs(prop.Value, localeTable, result);
                        }
                    }
                }
                break;
        }
    }
    
    extension(TableManager tables)
    {
        
        public Dictionary<long, string> GetTableAllTranslateDict(string locale, string tableName)
        {
            if (!tables.GenericFactory.TryGetGenericValue(tableName, out var table) 
                || !tables.I18nTables.TryGetTable(locale, out var localeTable)) return [];

            var result = new Dictionary<long, string>();
            foreach (var (_, value) in table)
            {
                CollectI18NRefs(value, localeTable, result);
            }
            return result;
        }

        public Dictionary<long, string> GetTableKeyTranslateDict(string locale, string tableName,
            string key)
        {
            if (!tables.GenericFactory.TryGetGenericValue(tableName, out var table)
                || !table.TryGetValue(key, out var value)
                || !tables.I18nTables.TryGetTable(locale, out var localeTable)) return [];

            var result = new Dictionary<long, string>();
            CollectI18NRefs(value, localeTable, result);
            return result;
        }

        public async ValueTask<Dictionary<long, string>> GetTableAllTranslateDictAsync(string locale, string tableName, CancellationToken cancellationToken = default)
        {
            if (!tables.I18nTables.TryGetTable(locale, out var localeTable)) return [];
            var table = await tables.GenericFactory.TryGetGenericValueAsync(tableName, cancellationToken);
            if (table is null) return [];

            var result = new Dictionary<long, string>();
            foreach (var (_, value) in table)
            {
                CollectI18NRefs(value, localeTable, result);
            }
            return result;
        }

        public async ValueTask<Dictionary<long, string>> GetTableKeyTranslateDictAsync(string locale, string tableName,
            string key, CancellationToken cancellationToken = default)
        {
            if (!tables.I18nTables.TryGetTable(locale, out var localeTable)) return [];
            var table = await tables.GenericFactory.TryGetGenericValueAsync(tableName, cancellationToken);
            if (table is null || !table.TryGetValue(key, out var value)) return [];

            var result = new Dictionary<long, string>();
            CollectI18NRefs(value, localeTable, result);
            return result;
        }
    }

    extension(IServiceCollection services)
    {

        public IServiceCollection AddDataTableManager()
        {
            return services.AddSingleton<TableManager>();
        }

        public IServiceCollection AddI18NTables(VfsDirectory vfsDir)
        {
            return services.AddI18NTables(vfsDir.InitializeAllLanguageTable());
        }

        public IServiceCollection AddI18NTables(IEnumerable<II18N> tables)
        {
            foreach (var ii18N in tables)
            {
                services.AddSingleton(ii18N);
            }

            return services;
        }
        
        public IServiceCollection AddDataTables()
        {
            services.AddLogging();
            // foreach (var type in Database.Endfield.Extensions.EndfieldDataExtensions.GetAllDataTableTypes())
            // {
            //     services.AddSingleton(type, sp => LoadDataTable(type, sp));
            //     services.AddSingleton(typeof(IDataTableInFile), sp => sp.GetRequiredService(type));
            // }
            //
            // Dictionary<string, Type> localeTypes = new()
            // {
            //     { Languages.Chinese.Locale, typeof(I18N<Languages.Chinese>) },
            //     { Languages.English.Locale, typeof(I18N<Languages.English>) },
            //     { Languages.Japanese.Locale, typeof(I18N<Languages.Japanese>) },
            // };
            //
            // foreach (var (locale, type) in localeTypes)
            // {
            //     services.AddSingleton(type, sp => LoadDataTable(type, sp, $"I18nTextTable_{locale}"));
            // }

            services
                .AddSingleton<GenericTableFactory>();
            services.AddSingleton<I18NTableList>();

            return services;
        }
    }

    [LoggerMessage(LogLevel.Information, "Starting loading spark buffer: {fileName}")]
    static partial void LogStartingLoadingSparkBufferFilename(ILogger<VfsDirectory> logger, string fileName);
}