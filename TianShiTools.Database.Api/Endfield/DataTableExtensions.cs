using BydTools.VFS;
using BydTools.VFS.SparkBuffer;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Endfield.Extensions;

namespace TianShiTools.Database.Api.Endfield;

public static partial class DataTableExtensions
{
    extension (IServiceCollection services)
    {
        public IServiceCollection AddAllDataTableFromVfs()
        {
            
            foreach (var type in EndfieldDataExtensions.GetAllDataTableTypes())
            {
                services.AddSingleton(type, sp =>
                {
                    var logger = sp.GetRequiredService<ILogger<IDataTableInFile>>();
                    var manager = sp.GetRequiredService<VfsManager>();
                    var vfsDir = manager.VfsDirectories
                        .First(dir => dir.Contains(EVFSBlockType.Table) && dir.Manifest is not null);
                    var vfsBlock = vfsDir[EVFSBlockType.Table];
                    var fileName = $"Data/TableCfg/{type.Name}.bytes";
                    if (!vfsBlock.TryGetFile(fileName, out var vfsFile))
                        throw new FileNotFoundException($"{fileName} not found in VFS");

                    LogStartingLoadingSparkBufferFilename(logger, fileName);
                    using var rawStream = vfsBlock.OpenFulfilledStream(vfsFile);
                    using var br = new BinaryReader(rawStream);
                    var dataTableStr = SparkBufferDumper.Decrypt(br);
                    var dataTable = type.LoadDataTableFromString(dataTableStr);

                    return dataTable;
                });
                services.AddSingleton(typeof(IDataTableInFile), sp => sp.GetRequiredService(type));
            }

            return services;
        }

    }
    [LoggerMessage(LogLevel.Information, "Starting loading spark buffer: {fileName}")]
    static partial void LogStartingLoadingSparkBufferFilename(ILogger<IDataTableInFile> logger, string fileName);

    extension(IServiceProvider services)
    {
        public void InitializeAllDataTables()
        {
            foreach (var _ in services.GetServices<IDataTableInFile>())
            {
                // do nothing, just for initializing
            }
        }
    }
}