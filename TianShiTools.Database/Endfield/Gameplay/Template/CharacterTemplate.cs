namespace TianShiTools.Database.Endfield.Gameplay.Template;

public readonly record struct CharacterTemplate(
    string CharacterId, 
    int Level, int Potential, 
    string[] Talents,
    EquipTemplate[] Equips);
