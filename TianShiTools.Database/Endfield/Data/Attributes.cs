namespace TianShiTools.Database.Endfield.Data;

public enum AttributeType
{
    Level = 0,
    MaxHp = 1,
    Atk = 2,
    Def = 3,
    PhysicalDamageTakenScalar = 4,
    FireDamageTakenScalar = 5,
    PulseDamageTakenScalar = 6,
    CrystDamageTakenScalar = 7,
    Weight = 8,
    CriticalRate = 9,
    CriticalDamageIncrease = 10,
    Hatred = 11,
    NormalAttackRange = 12,
    MoveSpeedScalar = 13,
    TurnRateScalar = 14,
    AttackRate = 15,
    SkillCooldownScalar = 16,
    NormalAttackDamageIncrease = 17,
    HpRecoveryPerSec = 18,
    HpRecoveryPerSecByMaxHpRatio = 19,
    MaxPoise = 20,
    PoiseRecTime = 21,
    MaxUltimateSp = 22,
    DamageTakenScalarWithPoise = 23,
    PoiseDamageTakenScalar = 24,
    PhysicalInflictionDamageScalar = 25,
    PoiseDamageOutputScalar = 26,
    BreakingAttackDamageTakenScalar = 27,
    UltimateSkillDamageIncrease = 28,
    HealOutputIncrease = 29,
    HealTakenIncrease = 30,
    PoiseRecTimeScalar = 31,
    NormalSkillDamageIncrease = 32,
    ComboSkillDamageIncrease = 33,
    KnockDownTimeAddition = 34,
    FireBurstDamageIncrease = 35,
    PulseBurstDamageIncrease = 36,
    CrystBurstDamageIncrease = 37,
    NaturalBurstDamageIncrease = 38,
    Str = 39,
    Agi = 40,
    Wisd = 41,
    Will = 42,
    LifeSteal = 43,
    UltimateSpGainScalar = 44,
    AtbCostAddition = 45,
    SkillCooldownAddition = 46,
    ComboSkillCooldownScalar = 47,
    NaturalDamageTakenScalar = 48,
    IgniteDamageScalar = 49,
    PhysicalDamageIncrease = 50,
    FireDamageIncrease = 51,
    PulseDamageIncrease = 52,
    CrystDamageIncrease = 53,
    NaturalDamageIncrease = 54,
    EtherDamageIncrease = 55,
    FireAbnormalDamageIncrease = 56,
    PulseAbnormalDamageIncrease = 57,
    CrystAbnormalDamageIncrease = 58,
    NaturalAbnormalDamageIncrease = 59,
    EtherDamageTakenScalar = 60,
    DamageToBrokenUnitIncrease = 61,
    WeaknessDmgScalar = 62,
    ShelterDmgScalar = 63,
    PhysicalEnhancedDmgIncrease = 64,
    FireEnhancedDmgIncrease = 65,
    PulseEnhancedDmgIncrease = 66,
    CrystEnhancedDmgIncrease = 67,
    NaturalEnhancedDmgIncrease = 68,
    EtherEnhancedDmgIncrease = 69,
    PhysicalVulnerableDmgIncrease = 70,
    FireVulnerableDmgIncrease = 71,
    PulseVulnerableDmgIncrease = 72,
    CrystVulnerableDmgIncrease = 73,
    NaturalVulnerableDmgIncrease = 74,
    EtherVulnerableDmgIncrease = 75,
    AtkIncreaseFactorFromStr = 76,
    AtkIncreaseFactorFromAgi = 77,
    AtkIncreaseFactorFromWisd = 78,
    AtkIncreaseFactorFromWill = 79,
    PhysicalDmgResistScalar = 80,
    NaturalDmgResistScalar = 81,
    CrystDmgResistScalar = 82,
    PulseDmgResistScalar = 83,
    FireDmgResistScalar = 84,
    EtherDmgResistScalar = 85,
    SlowActionSpeedScalar = 86,
    PhysicalAndSpellInflictionEnhance = 87,
    ShieldOutputIncrease = 88,
    ShieldTakenIncrease = 89,
    UnknownAttribute90 = 90,
    UnknownAttribute91 = 91,
    UnknownAttribute92 = 92,
}

public static class AttributeExtensions
{
    extension(AttributeType type)
    {
        public string Avatar => $"icon_attribute_{type.ToString().ToLower()}";
    }
}

public readonly record struct AttributeBlackboard(
    string key,
    double value,
    string valueStr
);

public readonly record struct AttributeShowConfig(
    I18nRef attributeHint,
    I18nRef[] attributeHintSubs,
    ModifierType attributeModifier,
    int charFullAttrDisplayType,
    int defaultDisplayType,
    int equipFullAttrDisplayType,
    int index,
    bool isReduce,
    I18nRef name,
    bool showDiffFromDefault,
    bool showPercent,
    string valueFormat);

public readonly record struct AttributeShowConfigList(AttributeShowConfig[] list)
{
    public I18nRef Name => list.First(i => !i.name.IsEmpty).name;
}

public class AttributeShowConfigTable : DataTable<AttributeShowConfigTable, AttributeShowConfigList>
{
    public AttributeShowConfigList this[AttributeType index] => base[(int)index]; 
}

public readonly record struct Attributes(
    AttributeType attributeType,
    string bigIconName,
    double defaultValue,
    bool hasMaxValue,
    bool hasMinValue,
    string iconName,
    double maxValue,
    double minValue);

public class AttributeMetaTable : DataTable<AttributeMetaTable, Attributes>
{
}

public enum ModifyAttributeType
{
    Specific = 0,
    
}

public readonly record struct AttributeModifier(
    AttributeType attrType,
    double attrValue,
    ModifierType modifierType,
    ModifyAttributeType modifyAttributeType = ModifyAttributeType.Specific)
{
    public static AttributeType ConvertToAtkAttribute(AttributeType attributeType)
    {
        return attributeType switch
        {
            AttributeType.Agi => AttributeType.AtkIncreaseFactorFromAgi,
            AttributeType.Str => AttributeType.AtkIncreaseFactorFromStr,
            AttributeType.Will => AttributeType.AtkIncreaseFactorFromWill,
            AttributeType.Wisd => AttributeType.AtkIncreaseFactorFromWisd,
            _ => throw new ArgumentOutOfRangeException(nameof(attributeType), attributeType, null)
        };
    }

    public static AttributeModifier FromAttribute(EndfieldAttribute attribute, ModifierType modifierType)
    {
        return new AttributeModifier(
            attribute.attrType,
            attribute.attrValue,
            modifierType);
    }

    public override string ToString()
    {
        return $"{attrType} {modifierType}  {attrValue}";
    }
}

public readonly record struct EndfieldAttribute(AttributeType attrType, double attrValue)
{
    public AttributeModifier ToModifier(ModifierType type) => new(
        attrType,
        attrValue,
        type,
        ModifyAttributeType.Specific);
}

public readonly record struct AttributeList(EndfieldAttribute[] attrs);

public enum ModifierType
{
    Addition = 0,
    Multiplier = 1,
    FinalAddition = 3,
    FinalMultiplier = 4,
    BaseAddition = 5,
    BaseMultiplier = 6,
    BaseFinalAddition = 7,
    BaseFinalMultiplier = 8,
    Enum = 9,
    None = 99999
}
