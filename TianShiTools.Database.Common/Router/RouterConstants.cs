using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace TianShiTools.Database.Common.Router;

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
        public IServiceCollection SetupTianShiToolsApi(Action<TianShiToolsApiOptions>? configure = null)
        {
            var apiOptions = new TianShiToolsApiOptions();
            configure?.Invoke(apiOptions);

            service.AddOpenApi(options =>
            {
                options.AddDocumentTransformer((document, context, arg3) =>
                {
                    if (apiOptions.ServerUrls is { Count: > 0 })
                    {
                        document.Servers = apiOptions.ServerUrls
                            .Select(url => new OpenApiServer { Url = url })
                            .ToList();
                    }

                    if (apiOptions.Title is { Length: > 0 })
                    {
                        document.Info.Title = apiOptions.Title;
                    }

                    if (apiOptions.Description is { Length: > 0 })
                    {
                        document.Info.Description = apiOptions.Description;
                    }

                    return Task.CompletedTask;
                });
            });
            service.AddMemoryCache();
            service.AddResponseCompression(options =>
            {
                options.EnableForHttps = true;
            });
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
            service.AddHealthChecks();

            return service;
        }
    }
}
