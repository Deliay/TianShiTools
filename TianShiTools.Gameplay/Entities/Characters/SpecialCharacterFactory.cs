using System.Diagnostics.CodeAnalysis;
using TianShiTools.Gameplay.Entities.Equipments.Weapons;

namespace TianShiTools.Gameplay.Entities.Characters;

public class SpecialCharacterFactory
{
    private Dictionary<string, Func<CharacterTemplate, GameplayCharacter>> _specialFactory = new();

    public void Register(string characterId, Func<CharacterTemplate, GameplayCharacter> factory)
    {
        _specialFactory.Add(characterId, factory);
    }

    public bool TryCreate(CharacterTemplate template, [NotNullWhen(true)] out GameplayCharacter? character)
    {
        if (!_specialFactory.TryGetValue(template.CharacterId, out var factory))
        {
            character = null;
            return false;
        }
        character = factory(template);
        return true;
    }
}