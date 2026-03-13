using System.Diagnostics;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

[DebuggerDisplay("{remark}")]
public readonly record struct AttributeSource(
    I18nRef name,
    string? remark = null,
    I18nRef? description = null);

public class AttributeDictionary : Dictionary<AttributeType, double>
{
    public void Addition(AttributeType type, double value)
    {
        // var floor = Math.Floor(value);
        if (base.ContainsKey(type)) base[type] += value;
        else base.Add(type, value);
    }

    public void Multiple(AttributeType type, double value)
    {
        // if (base.ContainsKey(type)) base[type] += Math.Round((base[type]) * value, MidpointRounding.AwayFromZero);
        if (base.ContainsKey(type)) base[type] += (base[type]) * value;
    }
}

public class AttributeContainer
{
    private readonly List<(AttributeSource, AttributeModifier)> _attributes = [];
    private readonly List<(AttributeSource, SkillPatchData)> _skills = [];

    public List<(AttributeSource, AttributeModifier)> Attributes => _attributes;
    public List<(AttributeSource, SkillPatchData)> Skills => _skills;

    public void AddSkill(AttributeSource source, SkillPatchData skill)
    {
        _skills.Add((source, skill));
    }
    
    public void Add(AttributeSource source, EndfieldAttribute endfieldAttribute, ModifierType modifierType)
    {
        Add(source, endfieldAttribute.ToModifier(modifierType));
    }

    public void Add(AttributeSource source, AttributeModifier modifier)
    {
        _attributes.Add((source, modifier));
    }

    public void Add(AttributeSource source, AttributeBlackboard blackboard)
    {
        switch (blackboard.key)
        {
            // TODO: move to weapon resolver
            case "agi":
                Add(source, new EndfieldAttribute(AttributeType.Agi, blackboard.value), ModifierType.Addition);
                break;
            case "atk":
                Add(source, new AttributeModifier(AttributeType.Atk, blackboard.value, ModifierType.BaseMultiplier));
                break;
            case "phy_spell_up":
                Add(source, new EndfieldAttribute(AttributeType.PhysicalAndSpellInflictionEnhance, blackboard.value),
                    ModifierType.Multiplier);
                break;
            case "phy_dmg_up":
                Add(source, new EndfieldAttribute(AttributeType.PhysicalDamageIncrease, blackboard.value), ModifierType.Multiplier);
                break;
            // TODO: move to buffer resolver
            case "attack": 
                Add(source, new AttributeModifier(AttributeType.Atk, blackboard.value, ModifierType.BaseMultiplier));
                break;
            case "duration":
                // Skip
                break;
            default:
                throw new InvalidOperationException($"Blackboard attribute unsupported {blackboard.key}");
        }
    }

    public void AddRange(AttributeSource source, IEnumerable<AttributeModifier> modifiers)
    {
        _attributes.AddRange(modifiers.Select(modifier => (source, modifier)));
    }
    
    public void AddRange(AttributeSource source, IEnumerable<AttributeBlackboard> modifiers)
    {
        foreach (var attributeBlackboard in modifiers)
        {
            Add(source, attributeBlackboard);
        }
    }
    
    public void AddRange(AttributeSource source, IEnumerable<EndfieldAttribute> modifiers, ModifierType modifierType)
    {
        foreach (var attribute in modifiers)
        {
            Add(source, attribute, modifierType);
        }
    }
    
    public void AddRange(AttributeContainer container)
    {
        _attributes.AddRange(container._attributes);
        _skills.AddRange(container._skills);
    }

    public AttributeDictionary Sum()
    {
        var dict = new AttributeDictionary();
        var attributeGroups = _attributes
            .Select(p => p.Item2)
            .GroupBy(m => m.modifierType)
            .ToDictionary(g => g.Key, g => g);

        if (attributeGroups.TryGetValue(ModifierType.BaseAddition, out var bfa))
        {
            foreach (var group in bfa.GroupBy(m => m.attrType))
            {
                dict.Addition(group.Key, group.Sum(m => m.attrValue));
            }
        } 
        if (attributeGroups.TryGetValue(ModifierType.BaseMultiplier, out var bfm))
        {
            foreach (var group in bfm.GroupBy(m => m.attrType))
            {
                dict.Multiple(group.Key, group.Sum(m => m.attrValue));
            }
        }
        if (attributeGroups.TryGetValue(ModifierType.BaseFinalAddition, out var bffa))
        {
            foreach (var group in bffa.GroupBy(m => m.attrType))
            {
                dict.Addition(group.Key, group.Sum(m => m.attrValue));
            }
        } 
        if (attributeGroups.TryGetValue(ModifierType.BaseFinalMultiplier, out var bffm))
        {
            foreach (var group in bffm.GroupBy(m => m.attrType))
            {
                dict.Multiple(group.Key, group.Sum(m => m.attrValue));
            }
        }
        if (attributeGroups.TryGetValue(ModifierType.Addition, out var add))
        {
            foreach (var group in add.GroupBy(m => m.attrType))
            {
                dict.Addition(group.Key, group.Sum(m => m.attrValue));
            }
        } 
        if (attributeGroups.TryGetValue(ModifierType.Multiplier, out var mul))
        {
            foreach (var group in mul.GroupBy(m => m.attrType))
            {
                dict.Multiple(group.Key, group.Sum(m => m.attrValue));
            }
        }
        if (attributeGroups.TryGetValue(ModifierType.FinalAddition, out var fa))
        {
            foreach (var group in fa.GroupBy(m => m.attrType))
            {
                dict.Addition(group.Key, group.Sum(m => m.attrValue));
            }
        } 
        if (attributeGroups.TryGetValue(ModifierType.FinalMultiplier, out var fm))
        {
            foreach (var group in fm.GroupBy(m => m.attrType))
            {
                dict.Multiple(group.Key, group.Sum(m => m.attrValue));
            }
        }

        return dict;
    }
}
