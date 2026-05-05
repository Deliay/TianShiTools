using BlazorWorker.WorkerCore;
using BlazorWorker.Extensions.JSRuntime;
using TianShiTools.Database;
using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Web.WebAssembly.Services;

namespace TianShiTools.Web.WebAssembly.Worker;

public class BackgroundLoaderContainer
{        
    private readonly IServiceProvider serviceProvider;
    private readonly IWorkerMessageService workerMessageService;

    public BackgroundLoaderContainer(IWorkerMessageService workerMessageService)
    {
        this.workerMessageService = workerMessageService;
        serviceProvider = Configure(new ServiceCollection()).BuildServiceProvider();
    }

    public T Resolve<T>() where T : notnull => serviceProvider.GetRequiredService<T>();

    private IServiceCollection Configure(IServiceCollection services)
    {
        return services
            .AddSingleton(workerMessageService)
            .AddBlazorWorkerJsRuntime()
            .AddSingleton<IndexedDbNetworkStorage>()
            .AddNetworkDataTable()
            .AddSingleton<INetworkStorage, IndexedDbNetworkStorage>(sp =>
                sp.GetRequiredService<IndexedDbNetworkStorage>())
            .AddNetworkDataTableHttpClient()
            .AddSingleton<BackgroundLoader>();
    }
}