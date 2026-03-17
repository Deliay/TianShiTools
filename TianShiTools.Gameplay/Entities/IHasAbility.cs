using TianShiTools.Gameplay.Abilities;

namespace TianShiTools.Gameplay.Entities;

public interface IHasAbility
{
    AbilityContainer GetAbilities();
}