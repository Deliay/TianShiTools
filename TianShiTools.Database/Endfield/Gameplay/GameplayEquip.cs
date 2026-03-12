using System;
using System.Collections.Generic;
using System.Linq;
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

    private readonly Dictionary<int, EquipAttributeModifier> _modifiers = equip
        .equipAttrModifiers
        .ToDictionary(attr => attr.attrIndex, attr => attr);
    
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

            foreach (var equipAttr in Attributes)
            {
                var modifier = _modifiers[equipAttr.attrIndex];
                var level = _attributes[equipAttr];
                
                yield return new AttributeModifier(
                    modifier.attrType,
                    modifier.attrValues[level],
                    modifier.modifierType,
                    modifier.modifyAttributeType);
            }
        }
    }
}