using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Entities.Equipments.Weapons.Gems;

namespace TianShiTools.Gameplay.Entities.Equipments.Weapons;

public class WeaponFactory(
    WeaponBasicTable weaponBasicTable,
    SkillPatchTable skillPatchTable, 
    GemTagIdTable gemTagIdTable, 
    GemTable gemTable,
    WeaponBreakThroughTemplateTable weaponBreakThroughTemplateTable,
    WeaponUpgradeTemplateTable weaponUpgradeTemplateTable,
    ItemTable itemTable,
    SpecialWeaponFactory specialWeaponFactory)
{
    public GameplayGem CreateFullyUpgradedGem(GameplayWeapon weapon)
    {
        var weaponInfo = weaponBasicTable[weapon.Id];
        var gems = weaponInfo.weaponSkillList
            .Select((skillId) =>
            {
                var skill = skillPatchTable[skillId];
                var gemId = gemTagIdTable[skill.GetBlankData().tagId];
                return new GameplayGemLore(gemTable[gemId], skillId == weaponInfo.weaponPotentialSkill ? 3 : 6);
            })
            .ToArray();
        return new GameplayGem(gems);
    }

    public GameplayGem CreateGem(GemTemplate gemTemplate)
    {
        return new GameplayGem(gemTemplate.Slots.Select(s => new GameplayGemLore(gemTable[s.gemId], s.level))
            .ToArray());
    }

    public GameplayWeapon CreateWeapon(WeaponTemplate weaponTemplate)
    {
        if (specialWeaponFactory.TryCreateWeapon(weaponTemplate, out var weapon)) return weapon;

        weapon = new GameplayGenericWeapon(weaponBreakThroughTemplateTable, skillPatchTable, weaponBasicTable,
            weaponUpgradeTemplateTable, itemTable, weaponTemplate.WeaponId);

        weapon.BreakthroughLevel = weaponTemplate.BreakthroughLevel;
        weapon.Level = weaponTemplate.Level;
        weapon.Potential = weaponTemplate.Potential;

        return weapon;
    }

    public GameplayWeapon CreateWeapon(WeaponTemplate weaponTemplate, GemTemplate gemTemplate)
    {
        var weapon = CreateWeapon(weaponTemplate);
        weapon.Gem = CreateGem(gemTemplate);
        return weapon;
    }
}
