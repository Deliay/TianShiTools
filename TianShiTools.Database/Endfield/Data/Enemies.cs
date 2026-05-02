namespace TianShiTools.Database.Endfield.Data;

public enum EnemyType
{
    Normal = 0,
    Elite = 1,
    Boss = 2,
    Advanced = 3,
    Leader = 4,
}

public readonly record struct EnemyData(
    string aiTemplateId,
    AttributeModifier[] attrModifiers,
    string attrTemplateId,
    double autoLockCancelTime,
    int autoLockCancelType,
    string[] bornBuffs,
    string enemyId,
    bool isDangerous,
    string modelId,
    bool serverDeathCheck,
    bool showBigEffect,
    bool showBigHeadbar,
    string templateId
);

public class EnemyTable : DataTable<EnemyTable, EnemyData> {}

public readonly record struct EnemyTemplateDisplayInfo(
    string[] abilityDescIds,
    I18nRef description,
    int displayType,
    string[] distributionIds,
    I18nRef name,
    I18nRef nickname,
    string[] tags,
    string templateId);

public class EnemyTemplateDisplayInfoTable : DataTable<EnemyTemplateDisplayInfoTable, EnemyTemplateDisplayInfo> {}

public readonly record struct EnemyTemplate(
    string templateId);

public class EnemyTemplateTable : DataTable<EnemyTemplateTable, EnemyTemplate> {}

public readonly record struct EnemyAbilityDesc(
    string abilityId,
    I18nRef description,
    I18nRef name);

public class EnemyAbilityDescTable : DataTable<EnemyAbilityDescTable, EnemyAbilityDesc> {}

public readonly record struct EnemyDisplayInfo(
    string[] abilityDescIds,
    I18nRef description,
    string enemyId,
    I18nRef name,
    I18nRef nickname,
    string templateId);

public class EnemyDisplayInfoTable : DataTable<EnemyDisplayInfoTable, EnemyDisplayInfo> {}

public readonly record struct EnemyAttributeTemplateData(
    double aoiRadius,
    double attackValueAgainstTower,
    double breakingAttackedAtbObtain,
    double crystDmgResistScalar,
    double fireDmgResistScalar,
    int initialSuperArmor,
    AttributeList[] levelDependentAttributes,
    AttributeList levelIndependentAttributes,
    double maxResilience,
    double naturalDmgResistScalar,
    double physicalDmgResistScalar,
    string[] poiseKnotBuffList,
    double[] poiseKnotPctList,
    double pulseDmgResistScalar,
    double pushedBackCoefficient,
    double resilienceDecreaseWhenHurt,
    double resilienceFullRecoverTime,
    double resilienceRecover,
    double resilienceRecoverInterval,
    int superArmorWhenResilienceZero,
    string templateId,
    int zeroPoiseSuperArmor
);

public readonly record struct EnemyDamageTakenLevel(
    int damageTakenLevel,
    double damageTakenScalar,
    I18nRef name);

public class EnemyDamageTakenLevelTable : DataTable<EnemyDamageTakenLevelTable, EnemyDamageTakenLevel> {}

public class EnemyAttributeTemplateTable : DataTable<EnemyAttributeTemplateTable, EnemyAttributeTemplateData> {}

public readonly record struct DisplayEnemyTypeData(
    I18nRef name);

public class DisplayEnemyTypeTable : DataTable<DisplayEnemyTypeTable, DisplayEnemyTypeData> {}

public readonly record struct EnemyTagData(
    string tagId,
    I18nRef tagText);

public class EnemyTagTable : DataTable<EnemyTagTable, EnemyTagData> {}

public readonly record struct EnemyRelatedDeathTipData(
    I18nRef[] tipContents);

public class EnemyRelatedDeathTips : DataTable<EnemyRelatedDeathTips, EnemyRelatedDeathTipData> {}

public readonly record struct WikiEnemyDropData(
    string[] dropItemIds);

public class WikiEnemyDropTable : DataTable<WikiEnemyDropTable, WikiEnemyDropData> {}
