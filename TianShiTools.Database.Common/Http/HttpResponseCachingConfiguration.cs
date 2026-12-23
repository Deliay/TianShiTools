using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace TianShiTools.Database.Common.Http;

public static class HttpResponseCachingConfiguration
{
    public static RouteHandlerBuilder AddResponseCacheHeader(this RouteHandlerBuilder routeHandlerBuilder, int maxAgeInSeconds)
    {
        var cacheControlValue = new StringValues($"public,max-age={maxAgeInSeconds}");
        return routeHandlerBuilder.AddEndpointFilter(async (context, next) =>
        {
            var method = context.HttpContext.Request.Method;
            if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method))
            {
                return await next(context);
            }

            var result = await next(context);

            if (context.HttpContext.Response.StatusCode is >= StatusCodes.Status200OK and < StatusCodes.Status400BadRequest)
            {
                context.HttpContext.Response.Headers.CacheControl = cacheControlValue;
            }

            return result;
        });
    }
}
