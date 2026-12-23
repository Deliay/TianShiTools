using System.Collections.Concurrent;
using System.Security.Cryptography;
using Cronos;
using Downloader;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Common.Endfield.GameVersion;

namespace TianShiTools.Database.Api.Endfield;

public partial class VfsBoostrapService(
    GameVersionService versionService, 
    VfsDirectory vfs,
    TableManager table,
    AudioManager audio,
    ILogger<VfsBoostrapService> logger,
    IServiceProvider serviceProvider,
    IHostApplicationLifetime appLifetime) : IVersionProvider
{
    const string StreamingAssets = "StreamingAssets";
    const string Persistent = "Persistent";
    private static readonly CronExpression CronExpr = CronExpression.Parse("0 * * * *");

    public static DateTimeOffset NextCheckUpdate => CronExpr.GetNextOccurrence(DateTimeOffset.UtcNow, TimeZoneInfo.Utc)
                                          ?? throw new InvalidOperationException("Cron expression is invalid");

    public string CurrentVersion { get; private set; } = "";
    public bool IsReady => !string.IsNullOrEmpty(CurrentVersion);
    private static readonly SemaphoreSlim Semaphore = new(1);

    private static readonly ConcurrentDictionary<string, IndexFile> _streamAssetsIndexes = new(StringComparer.Ordinal);

    private static bool TryLookupInStreamAssetsIndexes(string name, out IndexFile index)
    {
        return _streamAssetsIndexes.TryGetValue(name, out index);
    }

    private static void IndexIndexFile(VfsIndex index)
    {
        foreach (var indexFile in index.files)
        {
            _streamAssetsIndexes[indexFile.name] = indexFile;
        }
    }

    private static FileStream OpenAsyncReadStream(string filePath) => new(
        filePath,
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read,
        bufferSize: 81920,
        FileOptions.Asynchronous | FileOptions.SequentialScan);
    
    private async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _streamAssetsIndexes.Clear();
        var path = Path.Combine(Environment.EndfieldDirectory, StreamingAssets);
        var initialPath = Path.Combine(path, "index_initial.json");
        var mainPath = Path.Combine(path, "index_main.json");

        if (!File.Exists(initialPath) && !File.Exists(mainPath))
        {
            await CheckUpdateAsync(cancellationToken);
        }
        
        await using var initialStream = OpenAsyncReadStream(initialPath);
        await using var mainStream = OpenAsyncReadStream(mainPath);
        var initial = await IndexJsonContentDecrypter.Parse(initialStream, cancellationToken);
        var main = await IndexJsonContentDecrypter.Parse(mainStream, cancellationToken);
        IndexIndexFile(initial);
        IndexIndexFile(main);
    }

    private readonly SemaphoreSlim _downloadLock = new(4);
    private Func<string, string, Task> GetDownloader(string path, CancellationToken cancellationToken = default)
    {
        return async (file, destPath) =>
        {
            await _downloadLock.WaitAsync(cancellationToken);
            try
            {
                await using var downloadService = serviceProvider.GetRequiredService<DownloadService>();
                var lastProgressLoggingAt = DateTimeOffset.Now;
                downloadService.DownloadProgressChanged += (sender, args) =>
                {
                    if (DateTimeOffset.Now - lastProgressLoggingAt < TimeSpan.FromSeconds(5)) return;
                    LogDownloadingTaskFilePercentageSpeedMbytesS(destPath,
                        args.ProgressPercentage, args.AverageBytesPerSecondSpeed / 1048576d,
                        args.ReceivedBytesSize / 1048576d,
                        args.TotalBytesToReceive / 1048576d);
                    lastProgressLoggingAt = DateTimeOffset.Now;
                };
                await downloadService.DownloadFileTaskAsync($"{path}/{file}", destPath, cancellationToken);
                var retryCount = 10;
                while (!File.Exists(destPath) && retryCount > 0)
                {
                    await Task.Delay(1000, cancellationToken);
                    retryCount -= 1;
                }

                if (File.Exists(destPath)) return;
                throw new Exception("Download failed, wait library process exceed max retired count!");
            }
            finally
            {
                _downloadLock.Release();
            }
        };
    }

    private static async Task<bool> ChecksumCoreAsync(string md5, string filePath, CancellationToken cancellationToken = default)
    {
        await using var fileStream = OpenAsyncReadStream(filePath);
        var currentMd5Raw = await MD5.HashDataAsync(fileStream, cancellationToken);
        var currentMd5 = Convert.ToHexStringLower(currentMd5Raw);

        return currentMd5 == md5;
    }

    private async Task<bool> ChecksumAsync(IndexFile file, CancellationToken cancellationToken = default)
    {
        var persistentPath = Path.Combine(Environment.EndfieldDirectory, Persistent, file.name);
        var streamingAssetsPath = Path.Combine(Environment.EndfieldDirectory, StreamingAssets, file.name);
        var existsInPersistent = File.Exists(persistentPath);
        var existsInStreaming = File.Exists(streamingAssetsPath);
        var lookupResult = TryLookupInStreamAssetsIndexes(file.name, out var srcFile);
        // 如果文件StreamingAssets有，则看最新Persistent  hash和原始hash，相同则没有改变
        LogFileNameStreamingfolderexistsFileexistsPathPathIndexlookupIndexexists(file.name, existsInStreaming, streamingAssetsPath, lookupResult);
        if (existsInStreaming && lookupResult)
        {
            LogFileMd5StreamingindexStreamingmd5PersistentindexPersistentmd5(srcFile.md5, file.md5);
            if (file.md5 == srcFile.md5) return true;
            // 已经不同了则对比Persistent中的hash
        }
        // 其他情况都进行一次hash比对，或者是文件不存在，返回false
        var result = existsInPersistent && await ChecksumCoreAsync(file.md5, persistentPath, cancellationToken);

        // 比较成功如果是persistentPath的，则将文件移动到SA
        if (existsInPersistent && result)
        {
            if (File.Exists(streamingAssetsPath)) File.Delete(streamingAssetsPath);
            var dir = Path.GetDirectoryName(streamingAssetsPath);
            if (dir is { Length: > 0 } && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.Move(persistentPath, streamingAssetsPath);
            return true;
        }
        
        // 否则对比sa的
        return existsInStreaming && await ChecksumCoreAsync(file.md5, streamingAssetsPath, cancellationToken);
    }
    
    private static async Task<string> DownloadManifestAsync(Func<string, string, Task> downloader, EndfieldLatestResource file, CancellationToken cancellationToken = default)
    {
        var fileName = $"index_{file.name}.json";
        var targetFilePath = Path.Combine(Environment.EndfieldDirectory, "Persistent", $"{fileName}");
        var targetOldFilePath = Path.Combine(Environment.EndfieldDirectory, "Persistent", $"{fileName}.old");
        var targetDownloadPath = Path.Combine(Environment.EndfieldDirectory, "Persistent", $"{fileName}.download");
        await downloader(fileName, targetDownloadPath);
        
        if (File.Exists(targetOldFilePath)) File.Delete(targetOldFilePath);
        if (File.Exists(targetFilePath)) File.Move(targetFilePath, targetOldFilePath);
        File.Move(targetDownloadPath, targetFilePath);

        return targetFilePath;
    }

    private async Task DownloadAsync(Func<string, string, Task> downloader, IndexFile file, CancellationToken cancellationToken = default)
    {
        var targetFilePath = Path.Combine(Environment.EndfieldDirectory, Persistent, $"{file.name}");
        var targetSaFilePath = Path.Combine(Environment.EndfieldDirectory, StreamingAssets, $"{file.name}");
        var targetOldFilePath = Path.Combine(Environment.EndfieldDirectory, Persistent, $"{file.name}.old");
        var targetDownloadPath = Path.Combine(Environment.EndfieldDirectory, Persistent, $"{file.name}.download");
        await downloader(file.name, targetDownloadPath);
        
        if (File.Exists(targetOldFilePath)) File.Delete(targetOldFilePath);
        if (File.Exists(targetFilePath)) File.Move(targetFilePath, targetOldFilePath);
        File.Move(targetDownloadPath, targetFilePath);
        
        if (await ChecksumAsync(file, cancellationToken)) File.Delete(targetOldFilePath);
        else throw new InvalidOperationException("Downloaded file checksum failed!");
    }

    private async Task UpdateResource(EndfieldLatestResource endfieldLatestResource,
        CancellationToken cancellationToken = default)
    {
        LogUpdatingResourceTypeToVersionVer(endfieldLatestResource.name, endfieldLatestResource.version);
        var downloader = GetDownloader(endfieldLatestResource.path, cancellationToken);
        var path = await DownloadManifestAsync(downloader, endfieldLatestResource, cancellationToken);
        await using var indexStream = OpenAsyncReadStream(path);
        var index = await IndexJsonContentDecrypter.Parse(indexStream, cancellationToken);
        
        LogLoadedFilecountInVersionVer(index.files.Count, index.version);

        await Parallel.ForEachAsync(index.files, new ParallelOptions()
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2),
        }, async (file, ct) =>
        {

            if (await ChecksumAsync(file, ct))
            {
                LogFileFileIsUpToDate(file.name);
                return;
            }

            LogDownloadingFile(file.name);
            await DownloadAsync(downloader, file, ct);
        });
        
        // 每次完成都把manifest复制到sa，默认所有文件已经 up to date
        File.Copy(path, Path.Combine(Environment.EndfieldDirectory, StreamingAssets, $"index_{endfieldLatestResource.name}.json"), true);
    }
    
    private async Task CheckUpdateAsync(CancellationToken cancellationToken = default)
    {
        await Semaphore.WaitAsync(cancellationToken);
        try
        {
            var endfieldLatestData = await versionService.GetGameLatestDataAsync(cancellationToken);
            var extraConfig = await versionService.GetExtraConfigCoreAsync(endfieldLatestData, cancellationToken);
            var latest =
                await versionService.GetLatestResourcesAsync(endfieldLatestData, extraConfig, cancellationToken);
            var latestVersion = latest.res_version;
            if (latestVersion == CurrentVersion)
            {
                logger.LogInformation("No update available");
                return;
            }

            if (Environment.GetEnvironmentVariable("TIANSHITOOLS_DISABLE_UPDATE") is not { Length: > 0 })
            {
                LogUpdateAvailableFromCurrentToLatest(CurrentVersion, latestVersion);
                foreach (var endfieldLatestResource in latest.resources)
                {
                    await UpdateResource(endfieldLatestResource, cancellationToken);
                }
            }

            logger.LogInformation("Update complete, initializing VFS and DataTable");
            await vfs.InitializeAsync(cancellationToken: cancellationToken);
            await audio.InitializeAsync(cancellationToken);
            await table.InitializeAsync(cancellationToken);
            await audio.InitializeAudioDialogAsync(cancellationToken);
            await vfs.InitializeBundleAsync(cancellationToken);
            CurrentVersion = latestVersion;
        }
        finally
        {
            Semaphore.Release();
        }
    }
    
    private async Task UpdatePeriodicTask(CancellationToken cancellationToken = default)
    {
        await Semaphore.WaitAsync(cancellationToken);
        Semaphore.Release();
        var target = NextCheckUpdate;

        while (!cancellationToken.IsCancellationRequested)
        {
            if (target <= DateTimeOffset.UtcNow)
            {
                target = NextCheckUpdate;
            }
            if (target > DateTimeOffset.UtcNow)
            {
                LogNextCheckUpdateAtTimeUtc(target);
                await Task.Delay(target - DateTimeOffset.UtcNow, cancellationToken);
            }

            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
                for (var checkTimes = 0; checkTimes < 20; checkTimes++)
                {
                    await CheckUpdateAsync(cancellationToken);
                    if (!await timer.WaitForNextTickAsync(cancellationToken)) break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Periodic update check failed");
            }
            
            target = NextCheckUpdate;
        }
    }
    
    public void RunPeriodicUpdateCheckTask(CancellationToken cancellationToken = default)
    {
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, appLifetime.ApplicationStopping);
        _ = UpdatePeriodicTask(linkedCts.Token).ContinueWith(_ => linkedCts.Dispose(), TaskScheduler.Default);
    }

    public async Task PrepareAsync(CancellationToken cancellationToken = default)
    {
        
        await InitializeAsync(cancellationToken);
        await CheckUpdateAsync(cancellationToken);
        
        RunPeriodicUpdateCheckTask(cancellationToken);
    }

    [LoggerMessage(LogLevel.Information, "Current game version: {currentVersion}")]
    partial void LogCurrentGameVersionCurrentVersion(string currentVersion);

    [LoggerMessage(LogLevel.Information, "Update available from {current} to {latest}")]
    partial void LogUpdateAvailableFromCurrentToLatest(string current, string latest);

    [LoggerMessage(LogLevel.Information, "Updating resource '{type}' to version '{ver}'")]
    partial void LogUpdatingResourceTypeToVersionVer(string type, string ver);

    [LoggerMessage(LogLevel.Information, "Loaded {fileCount} in version {ver}")]
    partial void LogLoadedFilecountInVersionVer(int fileCount, string ver);

    [LoggerMessage(LogLevel.Information, "File {file} is up to date")]
    partial void LogFileFileIsUpToDate(string file);

    [LoggerMessage(LogLevel.Information, "Downloading {file}")]
    partial void LogDownloadingFile(string file);

    [LoggerMessage(LogLevel.Information, "Downloaded and verified {file}")]
    partial void LogDownloadedAndVerifiedFile(string file);

    [LoggerMessage(LogLevel.Information, "Next check update at: {time} UTC+0")]
    partial void LogNextCheckUpdateAtTimeUtc(DateTimeOffset time);

    [LoggerMessage(LogLevel.Information, "File {name}, StreamingFolderExists: {fileExists} (Path: {path}), IndexLookup: {indexExists}")]
    partial void LogFileNameStreamingfolderexistsFileexistsPathPathIndexlookupIndexexists(string name, bool fileExists, string path, bool indexExists);

    [LoggerMessage(LogLevel.Information, "File MD5 StreamingIndex: {streamingMd5}, PersistentIndex: {persistentMd5}")]
    partial void LogFileMd5StreamingindexStreamingmd5PersistentindexPersistentmd5(string streamingMd5, string persistentMd5);

    [LoggerMessage(LogLevel.Information, "Download started: {file}")]
    partial void LogDownloadStartedFile(string file);

    [LoggerMessage(LogLevel.Information, "Downloading {file}, {percentage:F}%, {speed:F}MBytes/s, {current:F}MiB/{total:F}MiB")]
    partial void LogDownloadingTaskFilePercentageSpeedMbytesS(string file, double percentage, double speed, double current, double total);
}