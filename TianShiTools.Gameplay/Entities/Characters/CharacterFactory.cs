using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Gameplay.Entities.Characters;

public class CharacterFactory(CharacterTable charaTable,
    CharacterPotentialTable potentialTable,
    PotentialTalentEffectTable potentialTalentEffectTable,
    CharGrowthTable charGrowthTable,
    SpecialCharacterFactory specialCharacterFactory)
{
    
    public GameplayCharacter Create(CharacterTemplate template)
    {
        if (specialCharacterFactory.TryCreate(template, out var character)) return character;
        character = new GenericGameplayCharacter(charaTable, potentialTable, potentialTalentEffectTable,
            charGrowthTable, template.CharacterId);
        
        character.Level = template.Level;
        character.Potential = template.Potential;
        character.EnableTalents(template.Talents);

        return character;
    } 
}
