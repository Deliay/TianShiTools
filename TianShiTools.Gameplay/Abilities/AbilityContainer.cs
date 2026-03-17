using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Gameplay.Abilities;

public class AbilityContainer
{
    private readonly List<AbilityModifier> _modifiers = [];
    private readonly List<AbilitySkill> _skills = [];
    
    public IEnumerable<AbilitySkill> Skills => _skills;
    public IEnumerable<AbilityModifier> Modifiers => _modifiers;
    
    public void AddModifier(params AbilityModifier[] modifier)
    {
        _modifiers.AddRange(modifier);
    }
    
    public void AddModifier(AbilitySource source, params AttributeModifier[] modifier)
    {
        _modifiers.AddRange(modifier.Select((m) => new AbilityModifier(source, m)));
    }

    public void AddSkill(params AbilitySkill[] skill)
    {
        _skills.AddRange(skill);
    }
    
    public void AddSkill(AbilitySource source, params SkillPatchData[] skills)
    {
        _skills.AddRange(skills.Select((m) => new AbilitySkill(source, m)));
    }

    public void AddContainer(AbilityContainer container)
    {
        _modifiers.AddRange(container._modifiers);
        _skills.AddRange(container._skills);
    }
    
    public virtual AttributeAggregator AggregateAttributes()
    {
        var dict = new AttributeAggregator();
        var attributeGroups = _modifiers
            .Select(p => p.Modifier)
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
