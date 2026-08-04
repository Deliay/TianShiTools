using System.Buffers;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using BydTools.VFS;
using BydTools.VFS.SparkBuffer;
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

            Parallel.ForEach(vfsBlock.Files.Where(f => f.StartsWith("Data/TableCfg/I18nTextTable_")), (path) =>
            {
                if (!vfsBlock.TryGetFile(path, out var vfsFile))
                    throw new FileNotFoundException($"{path} not found in VFS");

                bag.Add(I18N.LoadFromString(path, vfsBlock.ExtractAsSparkBuffer(vfsFile)));
            });

            return bag.OrderBy(c => c.Locale);
        }
    }
    

    extension(JsonElement jsonElement)
    {

        private bool IsI18NRefObject()
        {
            if (jsonElement.ValueKind != JsonValueKind.Object) return false;

            var hasId = false;
            var hasText = false;
            var count = 0;

            foreach (var prop in jsonElement.EnumerateObject())
            {
                count++;
                if (count > 2) return false;
                if (prop.Name == "id" && prop.Value.ValueKind == JsonValueKind.Number)
                    hasId = true;
                else if (prop.Name == "text" && prop.Value.ValueKind == JsonValueKind.String)
                    hasText = true;
            }

            return hasId && hasText && count == 2;
        }
        
        private IEnumerable<I18nRef> WalkI18NElement()
        {
            switch (jsonElement.ValueKind)
            {
                case JsonValueKind.Array:
                    foreach (var i18NRef in jsonElement.EnumerateArray().SelectMany(element => element.WalkI18NElement()))
                    {
                        yield return i18NRef;
                    }

                    break;
                case JsonValueKind.Object:
                    if (jsonElement.IsI18NRefObject())
                    {
                        yield return jsonElement.Deserialize<I18nRef>();
                    }
                    else
                    {
                        foreach (var i18NRef in jsonElement.EnumerateObject().SelectMany(jsonProperty => jsonProperty.Value.WalkI18NElement()))
                        {
                            yield return i18NRef;
                        }
                    }
                    break;
                case JsonValueKind.Undefined:
                case JsonValueKind.String:
                case JsonValueKind.Number:
                case JsonValueKind.True:
                case JsonValueKind.False:
                case JsonValueKind.Null:
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(jsonElement));
            }
        }
    }
    
    extension(TableManager tables)
    {
        
        public Dictionary<long, string> GetTableAllTranslateDict(string locale, string tableName)
        {
            if (!tables.GenericFactory.TryGetGenericValue(tableName, out var table) 
                || !tables.I18nTables.HasTable(locale)) return [];

            return table.Values.SelectMany(i => i.WalkI18NElement())
                .Where(i => !i.IsEmpty)
                .Distinct()
                .ToDictionary(i => i.id, i => tables.I18nTables.GetText(locale, i)!);
        }

        public Dictionary<long, string> GetTableKeyTranslateDict(string locale, string tableName,
            string key)
        {
            if (!tables.GenericFactory.TryGetGenericValue(tableName, out var table)
                || !table.TryGetValue(key, out var value)
                || !tables.I18nTables.HasTable(locale)) return [];

            return value.WalkI18NElement()
                .Where(i => !i.IsEmpty)
                .Distinct()
                .ToDictionary(i => i.id, i => tables.I18nTables.GetText(locale, i)!);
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
            foreach (var ii18N in vfsDir.InitializeAllLanguageTable())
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