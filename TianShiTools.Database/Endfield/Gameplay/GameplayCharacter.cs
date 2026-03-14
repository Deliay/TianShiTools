using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class GameplayCharacter(
    CharacterPotentialTable potentialTable,
    PotentialTalentEffectTable potentialTalentEffectTable,
    CharGrowthTable charGrowthTable,
    EquipSuitTable equipSuitTable,
    EquipTable equipTable,
    ItemTable itemTable,
    SkillPatchTable skillTable,
    Character chara) : IAggregatable
{
    public int Level { get; set => field = Math.Min(90, Math.Max(1, value)); } = 90;
    public int Potential { get; set => field = Math.Min(5, Math.Max(1, value)); } = 0;
    public CharacterAttributeList Attributes => chara.FindAttribute(AttributeType.Level, Level);
    public IEnumerable<CharacterPotential> AvailablePotentials => potentialTable[chara].GetPotentialByLevel(Potential);
    public HashSet<string> Talents { get; set; } = [];

    public void EnableTalent(string talentId) => Talents.Add(charGrowthTable[chara].talentNodeMap[talentId].nodeId);

    public void EnableTalents(params string[] talentIds)
    {
        foreach (var talentId in talentIds)
        {
            EnableTalent(talentId);
        }
    }
    public void DisableTalent(string talentId) => Talents.Remove(charGrowthTable[chara].talentNodeMap[talentId].nodeId);
    
    public GameplayWeapon? Weapon { get; set; }

    public GameplayEquips Equips { get; } = new(equipSuitTable, equipTable, skillTable, itemTable);
    
    public AttributeContainer Aggregate()
    {
        var container = new AttributeContainer();

        // level
        foreach (var attr in Attributes.Attribute.attrs)
        {
            container.Add(
                chara.name.ToSource($"Level_{Level}"), 
                attr, ModifierType.BaseAddition);
        }
        
        // potentials
        foreach (var potential in AvailablePotentials)
        {
            var effect = potentialTalentEffectTable[potential];
            foreach (var dataList in effect.dataList.Where(dataList => dataList.attrModifier != default))
            {
                container.Add(
                    potential.name.ToSource($"Potential_{potential.level}"), 
                    dataList.attrModifier);
            }
        }
        
        // equips
        container.AddRange(Equips.Aggregate());
        
        // weapon
        if (Weapon is not null)
        {
            container.AddRange(Weapon.Aggregate());
        }
        
        // base attributes from talents
        foreach (var talentId in Talents)
        {
            var talent = charGrowthTable[chara].talentNodeMap[talentId];
            container.Add(talent.attributeNodeInfo.title.ToSource(), talent.attributeNodeInfo.attributeModifier);
        }
        
        // atk% increase from main attribute
        var sum = container.Sum();
        var mainAttrAttackPercent = Math.Floor(sum[chara.mainAttrType]) * 0.5 / 100;
        var subAttrAttackPercent = Math.Floor(sum[chara.subAttrType]) * 0.2 / 100;
        var strHealth = Math.Floor(sum[AttributeType.Str]) * 5;
        
        container.Add(chara.name.ToSource("Main_Attribute"), new AttributeModifier(
            AttributeModifier.ConvertToAtkAttribute(chara.mainAttrType), 
            mainAttrAttackPercent, ModifierType.Addition));
        
        container.Add(chara.name.ToSource("Sub_Attribute"), new AttributeModifier(
            AttributeModifier.ConvertToAtkAttribute(chara.subAttrType), 
            subAttrAttackPercent, ModifierType.Addition));

        container.Add(chara.name.ToSource("Main_Attribute"), new AttributeModifier(
            AttributeType.Atk, mainAttrAttackPercent, ModifierType.BaseFinalMultiplier));
        container.Add(chara.name.ToSource("Sub_Attribute"), new AttributeModifier(
            AttributeType.Atk, subAttrAttackPercent, ModifierType.BaseFinalMultiplier));
        container.Add(chara.name.ToSource("Str_Attribute"), new AttributeModifier(
            AttributeType.MaxHp, strHealth, ModifierType.BaseAddition));
        return container;
    }
}
