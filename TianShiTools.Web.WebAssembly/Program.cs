using BlazorWorker.Core;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.FluentUI.AspNetCore.Components;
using TianShiTools.Database;
using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Web.WebAssembly;
using TianShiTools.Web.WebAssembly.Data;
using TianShiTools.Web.WebAssembly.Services;
using TianShiTools.Web.WebAssembly.Worker;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddNetworkDataTableHttpClient();
builder.Services.AddNetworkDataTable();
builder.Services.AddSingleton<IndexedDbNetworkStorage>();
builder.Services.AddSingleton<INetworkStorage, IndexedDbNetworkStorage>(sp =>
    sp.GetRequiredService<IndexedDbNetworkStorage>());
builder.Services.AddSingleton<GameVersionService>();
builder.Services.AddSingleton<ActivityTimeService>();
builder.Services.AddSingleton<KnownNetworkTextTable>();

builder.Services.AddMemoryCache();
builder.Services.AddFluentUIComponents();
builder.Services.AddSingleton<UpgradeCalculatorService>();
builder.Services.AddWorkerFactory();
builder.Services.AddSingleton<BackgroundLoaderService>();
builder.Services.AddSingleton<GenericNetworkTable>();

var app = builder.Build();

await app.Services.GetRequiredService<GameVersionService>().CheckAndUpdateGameVersionAsync();
_ = app.Services.GetRequiredService<BackgroundLoaderService>().RunBackgroundPreload();
await app.Services.GetRequiredService<KnownNetworkTextTable>().InitializeAsync();

await app.RunAsync();
