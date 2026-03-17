using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Abilities;

namespace TianShiTools.Gameplay.Entities.Characters;

public class GenericGameplayCharacter(
    CharacterTable charaTable,
    CharacterPotentialTable potentialTable,
    PotentialTalentEffectTable potentialTalentEffectTable,
    CharGrowthTable charGrowthTable,
    string characterId) : GameplayCharacter(charaTable, potentialTable, potentialTalentEffectTable, charGrowthTable, characterId)
{
    public override AbilityContainer GetAbilities()
    {
        var container = base.GetAbilities();
        
        var sum = container.AggregateAttributes();
        var mainAttrAttackPercent = Math.Floor(sum[Table.mainAttrType]) * 0.5 / 100;
        var subAttrAttackPercent = Math.Floor(sum[Table.subAttrType]) * 0.2 / 100;
        var strHealth = Math.Floor(sum[AttributeType.Str]) * 5;
        
        container.AddModifier(Table.name, new AttributeModifier(
            AttributeType.Atk, mainAttrAttackPercent, ModifierType.BaseFinalMultiplier));
        container.AddModifier(Table.name, new AttributeModifier(
            AttributeType.Atk, subAttrAttackPercent, ModifierType.BaseFinalMultiplier));
        container.AddModifier(Table.name, new AttributeModifier(
            AttributeType.MaxHp, strHealth, ModifierType.BaseAddition));

        return container;
    }
}