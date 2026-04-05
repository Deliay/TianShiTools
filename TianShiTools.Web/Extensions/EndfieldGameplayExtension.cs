using TianShiTools.Database.Endfield.Data;
using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Gameplay.Extensions;
using TianShiTools.Web.Services;
using TianShiTools.Web.Services.Upgrade;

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
            await services.AddEndfieldI18N<Languages.English>(path);
            services.AddSingleton<EndfieldLanguageProvider>();
            services.AddSingleton<UpgradeCalculatorService>();
        }
    }
}