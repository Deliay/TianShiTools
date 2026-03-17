using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Gameplay.Extensions;
using TianShiTools.Web.Services;

namespace TianShiTools.Web.Extensions;

public static class EndfieldGameplayExtension
{
    extension(IServiceCollection services)
    {
        public async ValueTask AddEndfieldComponents()
        {
            var path = Environment.GetEnvironmentVariable("ENDFIELD_TABLE_CFG_PATH")
                ?? throw new ArgumentException("Environment variable ENDFIELD_TABLE_CFG_PATH is not defined");

            await services.AddEndfieldGameplay(path);
            await services.AddEndfieldDataTableByRequirements(path, [typeof(Program).Assembly]);
            services.AddSingleton<EndfieldLanguageProvider>();
        }
    }
}