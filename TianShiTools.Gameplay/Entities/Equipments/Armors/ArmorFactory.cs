using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Gameplay.Entities.Equipments.Armors;

public class ArmorFactory(
    EquipTable equipTable,
    ItemTable itemTable,
    EquipSuitTable suitTable,
    SkillPatchTable skillPatchTable)
{
    public GameplayArmor CreateArmor(ArmorTemplate template)
    {
        var armor = new GameplayArmor(equipTable, itemTable, template.EquipId);
        foreach (var (attr, level) in armor.Table.displayAttrModifiers.Zip(template.EnhanceLevels))
        {
            armor[attr] = level;
        }
        return armor;
    }

    public GameplayArmors CreateArmors(ArmorsTemplate template)
    {
        var armors = new GameplayArmors(suitTable, skillPatchTable);
        foreach (var (slot, armorTemplate) in template.Equips)
        {
            var armor = CreateArmor(armorTemplate);
            armors[slot] = armor;
        }

        return armors;
    }
}
