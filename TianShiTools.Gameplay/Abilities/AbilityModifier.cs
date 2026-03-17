using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Gameplay.Abilities;

public readonly record struct AbilityModifier(AbilitySource Source, AttributeModifier Modifier);
