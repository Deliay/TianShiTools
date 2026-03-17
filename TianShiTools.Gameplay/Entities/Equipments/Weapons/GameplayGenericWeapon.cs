using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Abilities;

namespace TianShiTools.Gameplay.Entities.Equipments.Weapons;

public class GameplayGenericWeapon(
    WeaponBreakThroughTemplateTable weaponBreakThroughTemplateTable,
    SkillPatchTable skillPatchTable,
    WeaponBasicTable weaponBasicTable,
    WeaponUpgradeTemplateTable weaponUpgradeTemplateTable,
    ItemTable itemTable,
    string weaponId) : GameplayWeapon(weaponBasicTable, weaponId)
{
    
    public IEnumerable<SkillPatchData> GetWeaponSkills()
    {
        var breakthroughTemplate = weaponBreakThroughTemplateTable[Table.breakthroughTemplateId]
            .GetBoundsDataByBreakthroughLevel(BreakthroughLevel);
        return Table.weaponSkillList
            .Select(skillId => skillPatchTable[skillId])
            .Select((skill, index) => skill.GetPatchData(
                breakthroughTemplate[index],
                Gem?.GemLevelByTagId(skill.GetBlankData().tagId) ?? 0))
            .ToArray();
    }

    public override AbilityContainer GetAbilities()
    {
        var container = new AbilityContainer();
        var (baseAtk, _, _, _) = weaponUpgradeTemplateTable[Table.levelTemplateId].list.First(t => t.weaponLv == Level);
        container.AddModifier(new AbilityModifier(
            itemTable[Id].name,
            new AttributeModifier(AttributeType.Atk, baseAtk, ModifierType.BaseAddition)));
        
        foreach (var skillPatchData in GetWeaponSkills())
        {
            container.AddSkill(new AbilitySkill(
                skillPatchData.skillName, skillPatchData));
        }

        return container;
    }
}
