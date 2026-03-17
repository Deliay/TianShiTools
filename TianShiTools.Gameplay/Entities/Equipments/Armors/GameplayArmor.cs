using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Abilities;

namespace TianShiTools.Gameplay.Entities.Equipments.Armors;

public class GameplayArmor : IHasAbility
{
    private EquipDisplayAttributeModifierData BaseAttributes => Table.displayBaseAttrModifier;
    private EquipDisplayAttributeModifierData[] Attributes => Table.displayAttrModifiers;

    private readonly Dictionary<EquipDisplayAttributeModifierData, int> _attributes;

    private readonly Dictionary<int, EquipAttributeModifier[]> _modifiers;

    private readonly EquipTable _equipTable;
    private readonly ItemTable _itemTable;
    private readonly string _equipId;

    public GameplayArmor(EquipTable equipTable, ItemTable itemTable, string equipId)
    {
        _equipTable = equipTable;
        _itemTable = itemTable;
        _equipId = equipId;
        _modifiers = Table
            .equipAttrModifiers
            .GroupBy(attr => attr.attrIndex)
            .ToDictionary(attr => attr.Key, attr => attr.ToArray());
        _attributes = Table
            .displayAttrModifiers
            .ToDictionary(k => k, _ => 0);
    }

    public Equip Table => _equipTable[_equipId];
    
    public int this[EquipDisplayAttributeModifierData index]
    {
        get => _attributes[index];
        set => _attributes[index] = Math.Max(0, Math.Min(3, value));
    }
    
    public AbilityContainer GetAbilities()
    {
        var container = new AbilityContainer();
        var equipName = _itemTable[Table.itemId].name;
        container.AddModifier(equipName, BaseAttributes.ToAttributeModifier());

        foreach (var equipAttrs in Attributes)
        {
            var modifiers = _modifiers[equipAttrs.attrIndex];
            var level = _attributes[equipAttrs];
                
            foreach (var modifier in modifiers)
            {
                container.AddModifier(equipName, new AttributeModifier(
                    modifier.attrType,
                    modifier.attrValues[level],
                    modifier.modifierType,
                    modifier.modifyAttributeType));
            }
        }

        return container;
    }
}
