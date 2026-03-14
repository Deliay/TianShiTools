using TianShiTools.Database.Endfield.Gameplay;
using TianShiTools.Web.Services;

namespace TianShiTools.Web.Configure;

public static class EndfieldGameplayExtension
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddEndfieldComponents()
        {
            var path = Environment.GetEnvironmentVariable("ENDFIELD_TABLE_CFG_PATH")
                ?? throw new ArgumentException("Environment variable ENDFIELD_TABLE_CFG_PATH is not defined");

            services.AddSingleton(new Gameplay(path));
            services.AddSingleton<EndfieldDataProvider>();
            services.AddSingleton<EndfieldLanguageProvider>();
            return services;
        }
    }

    extension(IServiceProvider services)
    {
        public async ValueTask InitializeEndfieldComponentsAsync(CancellationToken cancellationToken = default)
        {
            await services.GetRequiredService<EndfieldLanguageProvider>().InitializeAsync(cancellationToken);
        }
    } 
}