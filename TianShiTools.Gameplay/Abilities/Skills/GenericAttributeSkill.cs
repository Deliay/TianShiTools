using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Entities;
using TianShiTools.Gameplay.Scenes;

namespace TianShiTools.Gameplay.Abilities.Skills;

public class GenericAttributeSkill(SkillPatchData data) : ISkill
{
    public void Apply(GameplayScene scene, IEntity triggerer)
    {
        var container = scene.AbilityContainers[triggerer];
    }
}