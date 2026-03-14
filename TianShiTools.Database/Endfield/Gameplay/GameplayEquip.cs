using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class GameplayEquip(Equip equip)
{
    public EquipDisplayAttributeModifierData BaseAttributes => equip.displayBaseAttrModifier;
    public EquipDisplayAttributeModifierData[] Attributes => equip.displayAttrModifiers;
    public Equip Equip => equip;

    private readonly Dictionary<EquipDisplayAttributeModifierData, int> _attributes = equip
        .displayAttrModifiers
        .ToDictionary(k => k, _ => 0);

    private readonly Dictionary<int, EquipAttributeModifier[]> _modifiers = equip
        .equipAttrModifiers
        .GroupBy(attr => attr.attrIndex)
        .ToDictionary(attr => attr.Key, attr => attr.ToArray());
    
    public int this[EquipDisplayAttributeModifierData index]
    {
        get => _attributes[index];
        set => _attributes[index] = Math.Max(0, Math.Min(3, value));
    }

    public AttributeModifier[] GetEquipModifiers()
    {
        return GetEquipModifiersCore().ToArray();
        
        IEnumerable<AttributeModifier> GetEquipModifiersCore()
        {
            yield return BaseAttributes.ToAttributeModifier();

            foreach (var equipAttrs in Attributes)
            {
                var modifiers = _modifiers[equipAttrs.attrIndex];
                var level = _attributes[equipAttrs];
                
                foreach (var modifier in modifiers)
                {
                    yield return new AttributeModifier(
                        modifier.attrType,
                        modifier.attrValues[level],
                        modifier.modifierType,
                        modifier.modifyAttributeType);
                }
            }
        }
    }
}