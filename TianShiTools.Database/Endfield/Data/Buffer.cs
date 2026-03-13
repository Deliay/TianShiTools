namespace TianShiTools.Database.Endfield.Data;

public readonly record struct EtherSubmitBuffShow(
    I18nRef effectContentText,
    int effectFlagLevel,
    string effectFlagType,
    string effectIcon,
    I18nRef effectLevelText,
    string effectSubIcon,
    I18nRef effectTitle
);

public class EtherSubmitBuffShowTable : DataTable<EtherSubmitBuffShowTable, EtherSubmitBuffShow> {}

public enum EffectType
{
    AddDropRate = 1,
    StaminaReduce = 2,
    AddBuff = 3,
    AddGlobalBuff = 4
}

public readonly record struct EtherSubmitGlobalEffect(
    AttributeBlackboard[] blackboard,
    int dp1,
    EffectType effectType);

public class EtherSubmitGlobalEffectTable : DataTable<EtherSubmitGlobalEffectTable, EtherSubmitGlobalEffect> {}
