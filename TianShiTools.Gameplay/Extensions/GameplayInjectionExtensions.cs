using Microsoft.Extensions.DependencyInjection;
using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Gameplay.Entities.Characters;
using TianShiTools.Gameplay.Entities.Equipments.Armors;
using TianShiTools.Gameplay.Entities.Equipments.Weapons;
using TianShiTools.Gameplay.Scenes;

namespace TianShiTools.Gameplay.Extensions;

public static class GameplayInjectionExtensions
{
    extension(IServiceCollection services)
    {
        public async ValueTask AddEndfieldGameplay(string tableCfg)
        {
            await services.AddEndfieldDataTableByRequirements(tableCfg,
                [typeof(GameplayInjectionExtensions).Assembly]);

            services.AddSingleton<WeaponFactory>();
            services.AddSingleton<SpecialWeaponFactory>();
            services.AddSingleton<ArmorFactory>();
            services.AddSingleton<CharacterFactory>();
            services.AddSingleton<SpecialCharacterFactory>();

            services.AddTransient<GameplayEventRepository>();
            services.AddTransient<GameplayEventDispatcher>();
            services.AddTransient<GameplayScene>();
        }
    }
}
