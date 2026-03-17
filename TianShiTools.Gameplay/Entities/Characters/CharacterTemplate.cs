namespace TianShiTools.Gameplay.Entities.Characters;

public readonly record struct CharacterTemplate(
    string CharacterId, 
    int Level,
    int Potential, 
    string[] Talents);
