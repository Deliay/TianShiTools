namespace TianShiTools.Database.Endfield.Data;

public enum EquipUnlockType
{
    DefaultUnlock = 0,
    AdventureLevel = 1,
    EquipFormulaChest = 2,
    DomainShop = 3,
}

public readonly record struct EquipItemData(
    bool autoCheckNotInFight,
    double castTime,
    int chargeCount,
    int checkTarget,
    string[] condParams,
    int condType,
    double cooldown,
    I18nRef equipDesc,
    I18nRef equipExtraDesc,
    string itemId,
    int levelUpChargeCount,
    int levelUpRecoverUpperCount,
    double recoverTime,
    int recoverUpperCount,
    int toMainCharCount,
    int useTarget
);

public class EquipItemTable : DataTable<EquipItemTable, EquipItemData> {}

public readonly record struct EquipPack(
    string iconId,
    bool isSuit,
    I18nRef name,
    string packId,
    int sortId);

public class EquipPackTable : DataTable<EquipPackTable, EquipPack> {}

public readonly record struct EquipSkill(
    int equipCnt,
    string skillID,
    int skillLv,
    string suitID,
    string suitLogoName,
    I18nRef suitName);

public readonly record struct EquipSuit(
    string[] equipList,
    EquipSkill[] list);

public class EquipSuitTable : DataTable<EquipSuitTable, EquipSuit> {}

public readonly record struct EquipDisplayAttributeModifierData(
    int attrIndex,
    AttributeType attrType,
    double attrValue,
    string compositeAttr,
    string enhanceGuaranteeTimesRuleId,
    int enhancedAttrIndex,
    double[] enhancedAttrValues,
    ModifierType modifierType
)
{
    public AttributeModifier ToAttributeModifier()
    {
        return new AttributeModifier(attrType, attrValue, modifierType);
    }
}

public readonly record struct EquipAttributeModifier(
    int attrIndex,
    AttributeType attrType,
    double[] attrValues,
    ModifierType modifierType,
    ModifyAttributeType modifyAttributeType);

public enum EquipPartType
{
    Body = 0,
    Hand = 1,
    EDC = 2,
}

public readonly record struct Equip(
    EquipDisplayAttributeModifierData[] displayAttrModifiers,
    EquipDisplayAttributeModifierData displayBaseAttrModifier,
    string domainId,
    EquipAttributeModifier[] equipAttrModifiers,
    string itemId,
    int minWearLv,
    EquipPartType partType, 
    string suitID);

public class EquipTable : DataTable<EquipTable, Equip> {}
