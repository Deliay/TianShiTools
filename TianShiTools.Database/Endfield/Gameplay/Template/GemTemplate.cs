namespace TianShiTools.Database.Endfield.Gameplay.Template;

public readonly record struct GemSkillTemplate(string GemId, int Level);

public readonly record struct GemTemplate(GemSkillTemplate[] Skills);
