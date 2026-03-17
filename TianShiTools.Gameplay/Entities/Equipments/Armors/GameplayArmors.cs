using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Abilities;

namespace TianShiTools.Gameplay.Entities.Equipments.Armors;

public class GameplayArmors(EquipSuitTable suitTable, SkillPatchTable skillPatchTable) : IHasAbility
{
    private Dictionary<GameplayArmorSlot, GameplayArmor> Armors { get; } = new();

    public GameplayArmor? this[GameplayArmorSlot index]
    {
        get => Armors.GetValueOrDefault(index);
        set
        {
            if (value is not null) Armors[index] = value;
            else Armors.Remove(index);
        }
    }

    public AbilityContainer GetAbilities()
    {
        var container = new AbilityContainer();
        
        foreach (var gameplayArmor in Armors.Values)
        {
            container.AddContainer(gameplayArmor.GetAbilities());
        }
        
        var suitCounts = Armors.Values.Select(e => e.Table.suitID)
            .GroupBy(suitId => suitId, (key, group) => (key, count: group.Count()));

        var suitSkills = suitCounts
            .SelectMany((kv) => suitTable[kv.key].list.Select(skill => (kv, skill)))
            .Where(p => p.kv.count >= p.skill.equipCnt);
        
        foreach (var (_, skill) in suitSkills)
        {
            container.AddSkill(skill.suitName, skillPatchTable[skill.skillID].GetPatchByLevel(skill.skillLv));
        }

        return container;
    }
}
