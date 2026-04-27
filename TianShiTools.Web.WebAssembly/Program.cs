using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.FluentUI.AspNetCore.Components;
using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Web.WebAssembly;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddNetworkDataTableHttpClient();
builder.Services.AddNetworkDataTable();
builder.Services.AddMemoryCache();
builder.Services.AddFluentUIComponents();

var app = builder.Build();
await app.Services.ConfigureEndfieldNetworkData();

await app.RunAsync();
