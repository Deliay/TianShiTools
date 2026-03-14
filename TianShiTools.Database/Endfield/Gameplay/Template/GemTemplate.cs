namespace TianShiTools.Database.Endfield.Gameplay.Template;

public readonly record struct GemSkillTemplate(string Gemini, int Leve);

public readonly record struct GemTemplate(GemSkillTemplate[] Skills);
