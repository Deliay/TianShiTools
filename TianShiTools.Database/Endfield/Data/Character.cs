using System.Collections;

namespace TianShiTools.Database.Endfield.Data;

public readonly record struct CharacterAttributeList(AttributeList Attribute, int breakStage)
{
    public double this[AttributeType index] => Attribute.attrs.FirstOrDefault(p => p.attrType == index).attrValue;
    
    public IEnumerable<EndfieldAttribute> AsEnumerable() => Attribute.attrs;
}

public readonly record struct CharacterCv(
    I18nRef ChiCVName,
    I18nRef EngCVName,
    I18nRef JapCVName,
    I18nRef KorCVName,
    string charId);

public enum ProfessionType
{
    GUARD = 0,
    DEFENDER = 2,
    SUPPORTER = 4,
    CASTER = 5,
    VANGUARD = 7,
    ASSAULT = 8,
}

public readonly record struct Character(
    CharacterAttributeList[] attributes,
    string[] charBattleTagIds,
    string charId,
    string charTypeId,
    CharacterCv cvName,
    bool dontInterruptCombo,
    string engName,
    AttributeType mainAttrType,
    I18nRef name,
    ProfessionType profession,
    string department,
    ProfileRecordData[] profileRecord,
    ProfileVoiceData[] profileVoice,
    int rarity,
    double resilienceDeductionFactor,
    int sortOrder,
    AttributeType subAttrType,
    int superArmor,
    WeaponType weaponType)
{
    public CharacterAttributeList FindAttribute(AttributeType type, double value)
    {
        return attributes
            .First((attr) => attr.Attribute.attrs.Any(p => p.attrType == type && p.attrValue == value));
    }

    public string RealCharacterId => charId == "chr_9000_endmin" ? "chr_0003_endminf" : charId;

    public static string GetStableCharacterId(string charId) =>
        charId == "chr_9000_endmin" ? "chr_0003_endminf" : charId;

    public string GetIconRoundAvatar()
    {
        return $"icon_round_{RealCharacterId}.webp";
    }

    public string GetIconAvatar()
    {
        return $"icon_{RealCharacterId}.webp";
    }
    
    public bool IsEndmin => charId is "chr_9000_endmin" or "chr_0003_endminf" or "chr_0002_endminm";

    public static int GetBreakthroughMinimalLevel(int breakthroughLevel)
    {
        return breakthroughLevel switch
        {
            0 => 1,
            1 => 20,
            2 => 40,
            3 => 60,
            4 => 80,
            _ => throw new ArgumentOutOfRangeException(nameof(breakthroughLevel), breakthroughLevel, null)
        };
    }
    public static int GetLevelMaxBreakthrough(int level)
    {
        return level switch
        {
            < 20 => 0,
            < 40 => 1,
            < 60 => 2,
            < 80 => 3,
            <= 90 => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, null)
        };
    }
}

public class CharacterTable : DataTable<CharacterTable, Character>
{
    public IEnumerable<Character> RealCharacters => this.Values
        .Where(c => c.charId != "chr_0002_endminm" && c.charId != "chr_0003_endminf");
}

public enum CharacterProfileUnlockType
{
    DefaultUnlock = 0,
    ReachBreakStage = 2,
    ReachFavorability = 4,
}

public readonly record struct ProfileRecordData(
    string charId,
    string id,
    I18nRef recordDesc,
    string recordID,
    int recordIndex,
    I18nRef recordTitle,
    CharacterProfileUnlockType unlockType,
    int unlockValue
);

public readonly record struct ProfileVoiceData(
    string charId,
    string id,
    CharacterProfileUnlockType unlockType,
    int unlockValue,
    string voId,
    I18nRef voiceDesc,
    int voiceIndex,
    I18nRef voiceTitle
);

public readonly record struct CharacterPotential(
    int[] itemCnts,
    string[] itemIds,
    int level,
    I18nRef name,
    string potentialEffectId,
    string unlockCardTopicItem,
    string[] unlockCharPictureItemList);

public readonly record struct CharacterPotentialUnlockBundle(
    CharacterPotential[] potentialUnlockBundle)
{
    public IEnumerable<CharacterPotential> GetPotentialByLevel(int level)
    {
        return potentialUnlockBundle.Where(p => p.level <= level);
    }
}

public class CharacterPotentialTable : DataTable<CharacterPotentialTable, CharacterPotentialUnlockBundle>
{
    public CharacterPotentialUnlockBundle this[Character character] => base[character.charId];
}

public readonly record struct CharacterBreakCost(
    int breakStage,
    string charId,
    I18nRef description,
    int equipTierLimit,
    I18nRef name,
    string nodeId,
    TalentNodeType nodeType,
    ItemStack[] requiredItem);

public class CharacterBreakCostMap : Dictionary<string, CharacterBreakCost>;

public enum SkillGroupType
{
    NormalAttack = 0,
    NormalSkill = 1,
    UltimateSkill = 2,
    ComboSkill = 3,
}

public readonly record struct CharacterSkillGroup(
    I18nRef desc,
    string icon,
    I18nRef name,
    string skillGroupId,
    SkillGroupType skillGroupType,
    string[] skillIdList);

public readonly record struct CharacterSkillLevelUp(
    int goldCost,
    ItemStack[] itemBundle,
    int level,
    string skillGroupId);

public readonly record struct CharacterTalentAttributeNodeInfo(
    AttributeModifier attributeModifier,
    int breakStage,
    I18nRef desc,
    int favorability,
    I18nRef title);

public readonly record struct CharacterTalentFactorySkillNode(
    int breakStage,
    int index,
    int level);

public readonly record struct CharacterTalentPassiveSkillNode(
    int breakStage,
    string iconId,
    int index,
    int level,
    I18nRef name,
    string talentEffectId);

public readonly record struct CharacterTalentNode(
    CharacterTalentAttributeNodeInfo attributeNodeInfo,
    CharacterTalentFactorySkillNode factorySkillNodeInfo,
    string nodeId,
    TalentNodeType nodeType,
    CharacterTalentPassiveSkillNode passiveSkillNodeInfo,
    ItemStack[] requiredItem);

public class CharacterTalentNodeMap : Dictionary<string, CharacterTalentNode> {}

public readonly record struct CharacterGrowth(
    CharacterBreakCostMap charBreakCostMap,
    string charId,
    string charTypeId,
    string defaultWeaponId,
    string engName,
    AttributeType mainAttrType,
    I18nRef name,
    ProfessionType profession,
    int rarity,
    Dictionary<string, CharacterSkillGroup> skillGroupMap,
    CharacterSkillLevelUp[] skillLevelUp,
    AttributeType subAttrType,
    CharacterTalentNodeMap talentNodeMap,
    WeaponType weaponType)
{
    public IEnumerable<string> SortedSkillGroupNames => skillGroupMap
        .OrderBy(p => p.Value.skillGroupType)
        .Select(p => p.Key);
}

public class CharGrowthTable : DataTable<CharGrowthTable, CharacterGrowth>
{
    public CharacterGrowth this[Character index] => base[index.charId];
}

public readonly record struct CharacterLevelUp(int exp, int gold);

public class CharLevelUpTable : DataTable<CharLevelUpTable, CharacterLevelUp> {}

public readonly record struct CharacterType(
    string charTypeId,
    string color,
    int damageType,
    string icon,
    I18nRef name);

public class CharTypeTable : DataTable<CharTypeTable, CharacterType> {}

public enum TalentNodeType
{
    None = 0,
    CharBreak = 1,
    EquipBreak = 2,
    Attr = 3,
    PassiveSkill = 4,
    FactorySkill = 5
}

public readonly record struct CharBreakNode(int breakStage, int equipTierLimit, string nodeId, TalentNodeType talentNodeType);

public class CharBreakNodeTable : DataTable<CharBreakNodeTable, CharBreakNode>;

public readonly record struct CharBreakStageData(
    int breakStage,
    int comboSkillLevel,
    int maxCharLevel,
    int minCharLevel,
    int normalAttackSkillLevel,
    int normalSkillLevel,
    int ultimateSkillLevel
);

public class CharBreakStageTable : DataTable<CharBreakStageTable, CharBreakStageData>;

public readonly record struct CharBreakData(
    List<string> availableExpItems,
    int breakStatus,
    int expType,
    int goldCost,
    int maxLevel
);

public class CharBreakTable : DataTable<CharBreakTable, CharBreakData>;

public readonly record struct SkillBbModifier(
    string bbKey,
    double floatValue,
    SkillModifierType modifyType,
    string skillId,
    string stringValue
);

public enum SkillTargetParamType
{
    None = 0,
    CostValue = 1,
    CoolDown = 2,
}

public readonly record struct SkillParamModifier(
    SkillModifierType modifyType,
    SkillTargetParamType paramType,
    double paramValue,
    string skillId
);

public enum SkillModifierType
{
    None = 0,
    Add = 1,
    Multiply = 2,
    Overwrite = 3,
}

public enum TalentModifierType
{
    None = 0,
    AddPassiveSkill = 1,
    ChangeSkillParam = 2,
    ChangeSkillBlackboard = 3,
    ModifyAttr = 4,
    AddBuff = 5,
}

public readonly record struct DataList(
    BuffBBData attachBuff,
    SkillBBData attachSkill,
    AttributeModifier attrModifier,
    TalentModifierType modifyType,
    SkillBbModifier skillBbModifier,
    SkillParamModifier skillParamModifier
);

public readonly record struct PotentialTalentEffectData(
    List<DataList> dataList,
    I18nRef desc,
    string id
)
{
    public double Sum(Func<DataList, bool> predicate, Func<DataList, double> selector)
    {
        return dataList.Where(predicate).Sum(selector);
    }

    public double SumAttribute(AttributeType type)
    {
        return Sum(data => data.attrModifier.attrType == type, data => data.attrModifier.attrValue);
    }

    public IEnumerable<AttributeBlackboard> Blackboards =>
        dataList.SelectMany(l =>
        {
            return l.modifyType switch
            {
                TalentModifierType.ChangeSkillBlackboard =>
                [
                    new AttributeBlackboard(
                        l.skillBbModifier.bbKey, l.skillBbModifier.floatValue, $"{l.skillBbModifier.floatValue}")
                ],
                TalentModifierType.AddBuff or TalentModifierType.AddPassiveSkill =>
                    l.attachBuff.blackboard
                        .Concat(l.attachSkill.blackboard),
                _ => throw new NotImplementedException(),
            };
        }).DistinctBy(k => k.key);
}

public class PotentialTalentEffectTable : DataTable<PotentialTalentEffectTable, PotentialTalentEffectData>
{
    public PotentialTalentEffectData this[CharacterPotential index]
        => base[index.potentialEffectId];
}

public readonly record struct CharProfession(
    I18nRef name,
    I18nRef desc,
    string iconId,
    ProfessionType profession,
    int sortId)
{
    public string Avatar => profession.Avatar;
}

public static class ProfessionExtensions
{
    extension(ProfessionType type)
    {
        public string Avatar => $"icon_profession_{(int)type}";
    }
}

public class CharProfessionTable : DataTable<CharProfessionTable, CharProfession>
{
    public CharProfession this[ProfessionType type] => base[$"{(int)type}"];
}

public readonly record struct CharacterTag(
    string[] behaviourHateTagIds,
    string[] behaviourUnavailableTagIds,
    string blocId,
    string blocTagId,
    string charId,
    string[] dispositionTagIds,
    string[] expertTagIds,
    string[] giftPreferTagId,
    string[] hobbyTagIds,
    string raceTagId);

public class CharacterTagTable : DataTable<CharacterTagTable, CharacterTag>
{
    public new CharacterTag this[string id] => base[id == "chr_9000_endmin" ? "chr_0003_endminf" : id];
}

public class CharBattleTagTable : DataTable<CharBattleTagTable, I18nRef>;

public readonly record struct CharWpnRecommend(
    string charId,
    string[] weaponIds1,
    string[] weaponIds2,
    string[] weaponIds3);

public class CharWpnRecommendTable : DataTable<CharWpnRecommendTable, CharWpnRecommend>;
