using Downloader;
using TianShiTools.AssetBundle;
using TianShiTools.Database.Common.Endfield.GameVersion;

namespace TianShiTools.Database.Api.Endfield;

public static class EndfieldDataExtensions
{
    extension(IServiceCollection service)
    {
        public IServiceCollection AddEndfieldComponents()
        {
            service.AddAssetBundle();
            service.AddDataTableManager();
            service.AddSingleton<I18nSearchService>();
            service.AddGameVersionService();
            service.AddSingleton<VfsBoostrapService>();
            service.AddSingleton<IVersionProvider>(sp => sp.GetRequiredService<VfsBoostrapService>());
            service.AddSingleton<AudioManager>();
            service.AddTransient(_ => new DownloadService(new DownloadConfiguration()
            {
                // split into 8 parts
                ChunkCount = 8,
                // download chunks as parallel (fast)        
                ParallelDownload = true,
                // cap concurrent connections to be a good citizen
                ParallelCount = 8,
                // retry transient network errors before giving up
                MaxTryAgainOnFailure = 5,
                // survive crashes/network drops with zero extra code
                EnableAutoResumeDownload = true,
                // cap RAM used for buffering (50MB)
                MaximumMemoryBufferBytes = 100 * 1024 * 1024,
                // fail early if there isn't enough disk space
                CheckDiskSizeBeforeDownload = true,
                // 0 = unlimited; set a value to limit speed B/s
                MaximumBytesPerSecond = 0,
                DownloadFileExtension = ".downloading"
            }));

            return service;
        }
    }
}