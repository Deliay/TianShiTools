using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace TianShiTools.Database.Api.Router;

public static class RouterConstants
{
    public const int CacheExpireTimes = (int)TimeSpan.SecondsPerHour * 2;
    public const int AssetsExpireTimes = (int)TimeSpan.SecondsPerDay * 7;

    extension(WebApplication app)
    {
        public void ConfigureCommonComponents()
        {
            app.UseResponseCompression();
            app.UseOutputCache();
            app.UseResponseCaching();
            app.MapOpenApi().CacheOutput();
            app.MapScalarApiReference().CacheOutput();
            app.UseExceptionHandler();
            app.UseCors();
            app.MapHealthChecks("/health", new HealthCheckOptions()
            {
                AllowCachingResponses = false,
            });
        }
    }

    extension(IServiceCollection service)
    {
        public IServiceCollection SetupTianShiToolsApi()
        {
            service.AddOpenApi(options =>
            {
                options.AddDocumentTransformer((document, context, arg3) =>
                {
                    document.Servers =
                    [
                        new OpenApiServer()
                        {
                            Url = "https://endfield-assets.fffdan.com/",
                        },

                        new OpenApiServer()
                        {
                            Url = "http://localhost:5298/",
                        }
                    ];
                    document.Info.Description = "本网站为同好爱好者项目，与鹰角网络和 Gryphline 官方无关。所有商标权利均归属其各自所有者。如有侵权，请联系admin@remiliascarlet.com。";
                    return Task.CompletedTask;
                });
            });
            service.AddOutputCache();
            service.AddMemoryCache();
            service.AddResponseCompression();
            service.AddCors((cfg) =>
                cfg.AddDefaultPolicy((policy) => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
            service.AddExceptionHandler(cfg => cfg.ExceptionHandler = async req =>
            {
                req.Response.StatusCode = StatusCodes.Status400BadRequest;
                var exceptionFeature = req.Features.Get<IExceptionHandlerPathFeature>();
                if (exceptionFeature?.Error is { } ex)
                {
                    await req.Response.WriteAsync(ex.Message);
                }
                else
                {
                    await req.Response.WriteAsync("An unknown error was thrown when processing your request.");
                }
            });
            service.AddOutputCache(cfg =>
            {
                cfg.DefaultExpirationTimeSpan = TimeSpan.FromHours(2);
                cfg.AddBasePolicy(b => b.Expire(TimeSpan.FromHours(2)).Cache());
            });
            service.AddResponseCaching();
            service.AddHealthChecks();

            return service;
        }
    }
}