using System.Buffers;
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
        using var rawStream = vfsBlock.OpenVfsFulfilledStream(vfsFile);
        using var br = new BinaryReader(rawStream);
        ArrayPool<SparkBuffer>.Shared.Rent(1);
        var dataTableStr = SparkBuffer.Decrypt(br);
        return type.LoadDataTableFromString(dataTableStr);
    }

    extension(IServiceCollection services)
    {

        public IServiceCollection AddDataTableManager()
        {
            return services.AddSingleton<TableManager>();
        }

        public IServiceCollection AddDataTables()
        {
            services.AddLogging();
            foreach (var type in EndfieldDataExtensions.GetAllDataTableTypes())
            {
                services.AddSingleton(type, sp => LoadDataTable(type, sp));
                services.AddSingleton(typeof(IDataTableInFile), sp => sp.GetRequiredService(type));
            }

            Dictionary<string, Type> localeTypes = new()
            {
                { Languages.Chinese.Locale, typeof(I18N<Languages.Chinese>) },
                { Languages.English.Locale, typeof(I18N<Languages.English>) },
                { Languages.Japanese.Locale, typeof(I18N<Languages.Japanese>) },
            };

            foreach (var (locale, type) in localeTypes)
            {
                services.AddSingleton(type, sp => LoadDataTable(type, sp, $"I18nTextTable_{locale}"));
                services.AddSingleton(typeof(II18N), sp => sp.GetRequiredService(type));
            }

            services
                .AddSingleton<GenericTableFactory>();
            services.AddSingleton<I18NTableList>();

            return services;
        }
    }

    [LoggerMessage(LogLevel.Information, "Starting loading spark buffer: {fileName}")]
    static partial void LogStartingLoadingSparkBufferFilename(ILogger<VfsDirectory> logger, string fileName);
}