using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using TianShiTools.Database.Cloudflare.Api;
using TianShiTools.Database.Cloudflare.Api.Cdn;
using TianShiTools.Database.Cloudflare.Api.Router;
using TianShiTools.Database.Cloudflare.Api.Storage;
using TianShiTools.Database.Common.Router;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCloudflareApiComponents(builder.Configuration);

// Lightweight API setup: intentionally omits in-process OutputCache and IMemoryCache
// because Cloudflare Edge Cache + R2 serve as the authoritative cache layers.
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "TianShiTools Cloudflare Database API";
        document.Info.Description = "Low-memory streaming unpack engine with dual-track R2 storage for Cloudflare Containers + Workers";
        return Task.CompletedTask;
    });
});
builder.Services.AddCors(cfg =>
    cfg.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
builder.Services.AddExceptionHandler(cfg => cfg.ExceptionHandler = async ctx =>
{
    ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
    var feature = ctx.Features.Get<IExceptionHandlerPathFeature>();
    await ctx.Response.WriteAsync(feature?.Error?.Message ?? "An unexpected error occurred.");
});
builder.Services.AddHealthChecks();

var app = builder.Build();

var apiOptions = app.Services.GetRequiredService<IOptions<CloudflareApiOptions>>().Value;
if (apiOptions.BootstrapOnStartup)
{
    var bootstrapper = app.Services.GetRequiredService<CloudflareVfsBootstrapService>();
    await bootstrapper.EnsureInitializedAsync();
}

app.UseExceptionHandler();
app.UseCors();
app.MapOpenApi();
app.MapScalarApiReference();
app.MapHealthChecks("/health", new HealthCheckOptions { AllowCachingResponses = false });

app.RegisterCloudflareVersionRouters();
app.RegisterCloudflareTableRouters();
app.RegisterCloudflareI18nRouters();
app.RegisterCloudflareBundleRouters();
app.RegisterCloudflareAudioRouters();
app.RegisterCloudflareVideoRouters();
app.RegisterInternalAdminRouters();

app.Run();
