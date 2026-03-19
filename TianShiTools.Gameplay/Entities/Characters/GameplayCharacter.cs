using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Abilities;
using TianShiTools.Gameplay.Entities.Equipments.Armors;
using TianShiTools.Gameplay.Entities.Equipments.Weapons;

namespace TianShiTools.Gameplay.Entities.Characters;

public abstract class GameplayCharacter(
    CharacterTable charaTable,
    CharacterPotentialTable potentialTable,
    PotentialTalentEffectTable potentialTalentEffectTable,
    CharGrowthTable charGrowthTable,
    string characterId) : AbstractEntity
{
    public string Id => Table.charId;
    public Character Table => charaTable[characterId];
    public int Level { get; set => field = Math.Min(90, Math.Max(1, value)); } = 90;
    public int Potential { get; set => field = Math.Min(5, Math.Max(0, value)); } = 0;
    public CharacterAttributeList TableAttributes => Table.FindAttribute(AttributeType.Level, Level);
    public IEnumerable<(CharacterPotential, PotentialTalentEffectData)> AvailablePotentialEffects =>
        potentialTable[Table].GetPotentialByLevel(Potential)
            .Select(p => (p, potentialTalentEffectTable[p]));
    
    private readonly HashSet<string> _enabledTalents = [];
    public IReadOnlySet<string> EnabledTalents => _enabledTalents;
    public IEnumerable<string> AllTalents => charGrowthTable[Table].talentNodeMap.Keys;
    
    public GameplayWeapon? Weapon { get; set; }

    public GameplayArmors? Armors { get; set; }

    
    public void EnableTalent(string talentId) => _enabledTalents.Add(charGrowthTable[Table].talentNodeMap[talentId].nodeId);

    public void EnableTalents(params string[] talentIds)
    {
        foreach (var talentId in talentIds)
        {
            EnableTalent(talentId);
        }
    }
    public void DisableTalent(string talentId) => _enabledTalents.Remove(charGrowthTable[Table].talentNodeMap[talentId].nodeId);

    public void ReplaceTalents(IEnumerable<string> talentIds)
    {
        _enabledTalents.Clear();
        foreach (var talentId in talentIds)
        {
            _enabledTalents.Add(talentId);
        }
    }
    
    public override AbilityContainer GetAbilities()
    {
        var container = new AbilityContainer();
        // level
        foreach (var attr in TableAttributes.AsEnumerable())
        {
            container.AddModifier(
                Table.name, 
                AttributeModifier.FromAttribute(attr, ModifierType.BaseAddition));
        }

        var potentials = potentialTable[Table].GetPotentialByLevel(Potential);
        
        // potentials
        foreach (var potential in potentials)
        {
            var effect = potentialTalentEffectTable[potential];
            foreach (var dataList in effect.dataList.Where(dataList => dataList.attrModifier != default))
            {
                container.AddModifier(potential.name, dataList.attrModifier);
            }
        }

        if (Armors is not null)
        {
            container.AddContainer(Armors.GetAbilities());
        }
        
        // weapon
        if (Weapon is not null)
        {
            container.AddContainer(Weapon.GetAbilities());
        }

        // base attributes from talents
        foreach (var talentId in EnabledTalents)
        {
            var talent = charGrowthTable[Table].talentNodeMap[talentId];
            container.AddModifier(talent.attributeNodeInfo.title, talent.attributeNodeInfo.attributeModifier);
        }
        
        return container;
    }
}