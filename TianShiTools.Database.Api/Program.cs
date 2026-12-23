using TianShiTools.Database.Api.Endfield;
using TianShiTools.Database.Api.Router;
using TianShiTools.Database.Common.Router;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndfieldComponents();
builder.Services.SetupTianShiToolsApi();

var app = builder.Build();

var bootstrapper = app.Services.GetRequiredService<VfsBoostrapService>();

await bootstrapper.PrepareAsync();
app.ConfigureCommonComponents();

app.RegisterGameVersionRouters();
app.RegisterTableCfgRouters();
app.RegisterI18nRouter();
app.RegisterVfsRouter();
app.RegisterAudioRouters();
app.RegisterBundleRouters();
app.RegisterVideoRouters();
app.RegisterJsonRouter();

app.Run();
