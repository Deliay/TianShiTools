using TianShiTools.Database.Common.Router;
using TianShiTools.Database.Direct.Api;
using TianShiTools.Database.Direct.Api.Cdn;
using TianShiTools.Database.Direct.Api.Router;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDirectApiComponents(builder.Configuration);
builder.Services.SetupTianShiToolsApi(options =>
{
    options.Title = "TianShiTools Direct Database API";
    options.Description = "Direct CDN-stream unpacking API with dual-track S3 caching (versioned tables/json, shared long-term media) for Arknights: Endfield";
});

var app = builder.Build();

var bootstrapper = app.Services.GetRequiredService<CdnVfsBootstrapService>();
await bootstrapper.PrepareAsync();

app.ConfigureCommonComponents();
app.RegisterGameVersionRouters();
app.RegisterDirectTableRouters();
app.RegisterDirectI18nRouters();
app.RegisterDirectBundleRouters();
app.RegisterDirectAudioRouters();
app.RegisterDirectVideoRouters();

app.Run();
