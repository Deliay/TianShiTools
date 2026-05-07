using BlazorWorker.BackgroundServiceFactory;
using BlazorWorker.Core;
using TianShiTools.Database;

namespace TianShiTools.Web.WebAssembly.Worker;

public class BackgroundLoaderService(IWorkerFactory workerFactory)
{
    public event EventHandler<string>? OnProgressUpdated;

    private readonly TaskCompletionSource _initializeCompletionSource = new();
    public Task Initializing => _initializeCompletionSource.Task;
    private readonly Dictionary<string, TaskCompletionSource> _loadingTasks = new();
    private readonly SemaphoreSlim _lock = new(1);

    private async ValueTask MarkDataNameLoaded(string name)
    {
        await _lock.WaitAsync();
        try
        {
            if (!_loadingTasks.TryGetValue(name, out var tcs))
            {
                _loadingTasks.Add(name, tcs = new TaskCompletionSource());
            }

            tcs.TrySetResult();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask<Task> WaitTableInitialized<TTable, TData>(NetworkDataTable<TTable, TData> instance) 
        where TTable : DataTable<TTable, TData>
    {
        await _lock.WaitAsync();
        try
        {
            var name = typeof(TTable).Name;
            if (!_loadingTasks.TryGetValue(name, out var tcs))
            {
                _loadingTasks.Add(name, tcs = new TaskCompletionSource());
            }

            return tcs.Task;
        }
        finally
        {
            _lock.Release();
        }
    }
    
    public async Task RunBackgroundPreload()
    {
        await using var worker = await workerFactory.CreateAsync();
        await using var service =
            await worker.CreateBackgroundServiceUsingFactoryAsync<BackgroundLoaderContainer, BackgroundLoader>(
                factory => factory.Resolve<BackgroundLoader>(),
                options =>
                {
#if RELEASE
                options.UseFingerprinting = true;
#endif
                    options.EnvMap["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1";
                });
        
        
        worker.IncomingMessage += async (sender, s) =>
        {
            OnProgressUpdated?.Invoke(sender, s);
            if (s.EndsWith(" Loaded")) await MarkDataNameLoaded(s[0..^7]);
        };

        await service.RunAsync(s => s.PreCacheCommonTable());
        _initializeCompletionSource.SetResult();
    }
}