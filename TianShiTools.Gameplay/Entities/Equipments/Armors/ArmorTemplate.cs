namespace TianShiTools.Gameplay.Entities.Equipments.Armors;

public readonly record struct ArmorTemplate(string EquipId, int[] EnhanceLevels);

public readonly record struct ArmorsTemplate((GameplayArmorSlot, ArmorTemplate)[] Equips);
