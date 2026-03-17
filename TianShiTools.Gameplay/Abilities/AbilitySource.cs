using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Gameplay.Abilities;

public readonly record struct AbilitySource(I18nRef Source, string? Remark)
{
    public static implicit operator AbilitySource(I18nRef i18NRef)
    {
        return new AbilitySource(i18NRef, null);
    }   
}
