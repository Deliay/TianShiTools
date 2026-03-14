namespace TianShiTools.Database.Endfield.Gameplay.Template;

public enum EquipSlot
{
    Body,
    Hand,
    Arm1,
    Arm2,
}

public readonly record struct EquipTemplate(EquipSlot Slot, string EquipId, int[] EnhanceLevels);

public readonly record struct EquipsTemplate(EquipTemplate[] Equips);
