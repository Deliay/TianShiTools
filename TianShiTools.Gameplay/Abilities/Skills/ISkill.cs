using TianShiTools.Gameplay.Entities;
using TianShiTools.Gameplay.Scenes;

namespace TianShiTools.Gameplay.Abilities.Skills;

public interface ISkill
{
    public void Apply(GameplayScene scene, IEntity triggerer);
}