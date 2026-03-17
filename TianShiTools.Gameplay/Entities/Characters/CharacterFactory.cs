using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Entities.Equipments.Armors;

namespace TianShiTools.Gameplay.Entities.Characters;

public class CharacterFactory(CharacterTable charaTable,
    CharacterPotentialTable potentialTable,
    PotentialTalentEffectTable potentialTalentEffectTable,
    CharGrowthTable charGrowthTable,
    SpecialCharacterFactory specialCharacterFactory,
    EquipSuitTable equipSuitTable,
    SkillPatchTable skillPatchTable,
    ArmorFactory armorFactory)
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

    public GameplayCharacter Create(CharacterTemplate template, ArmorsTemplate armorsTemplate)
    {
        var character = Create(template);
        character.Armors = armorFactory.CreateArmors(armorsTemplate);

        return character;
    }
}
