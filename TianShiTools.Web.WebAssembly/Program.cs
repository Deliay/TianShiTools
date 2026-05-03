using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.FluentUI.AspNetCore.Components;
using Microsoft.JSInterop;
using TianShiTools.Database;
using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Web.WebAssembly;
using TianShiTools.Web.WebAssembly.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddNetworkDataTableHttpClient();
builder.Services.AddNetworkDataTable();
builder.Services.AddSingleton<IndexedDbNetworkStorage>();
builder.Services.AddSingleton<INetworkStorage, IndexedDbNetworkStorage>(sp =>
    sp.GetRequiredService<IndexedDbNetworkStorage>());
builder.Services.AddSingleton<GameVersionService>();

builder.Services.AddMemoryCache();
builder.Services.AddFluentUIComponents();
builder.Services.AddSingleton<CommonTableService>();
builder.Services.AddSingleton<UpgradeCalculatorService>();

var app = builder.Build();

await app.Services.GetRequiredService<GameVersionService>().CheckAndUpdateGameVersionAsync();

await app.Services.ConfigureEndfieldNetworkData();

await app.RunAsync();
