namespace TianShiTools.Database.Endfield.Data;

public enum SkillCostType
{
    UltimateSp = 0,
    Atb,
    
}

public readonly record struct SkillPatchData(
    AttributeBlackboard[] blackboard,
    double coolDown,
    SkillCostType costType,
    double costValue,
    I18nRef description,
    IconBgType iconBgType,
    string iconId,
    int level,
    int maxChargeTime,
    string skillId,
    I18nRef skillName,
    string[] subDescList,
    I18nRef[] subDescNameList,
    string tagId
);

public readonly record struct SkillData(
    SkillPatchData[] SkillPatchDataBundle
)
{
    public SkillPatchData GetPatchData(SkillLevelBound bound, int extraSkillLevel)
    {
        var level = Math.Min(bound.upperBound, bound.lowerBound + extraSkillLevel);
        return GetPatchByLevel(level);
    }
    public SkillPatchData GetBlankData()
    {
        return SkillPatchDataBundle.First(s => s.level == 1);
    }
    public SkillPatchData GetMaxData()
    {
        return SkillPatchDataBundle.MaxBy(s => s.level);
    }

    public SkillPatchData GetPatchByLevel(int level)
    {
        return SkillPatchDataBundle.First(s => s.level == level);
    }
}

public class SkillPatchTable : DataTable<SkillPatchTable, SkillData>;

public readonly record struct SpaceshipSkill(
    I18nRef desc,
    int effectType,
    string icon,
    string id,
    int level,
    I18nRef name,
    ConditionParameter[] parameters,
    int roomType,
    string skillNamePostfix,
    int sortId,
    I18nRef talentName);

public class SpaceshipSkillTable : DataTable<SpaceshipSkillTable, SpaceshipSkill>;


public readonly record struct SpaceshipCharSkill(
    string charId,
    string skillId,
    int skillIndex,
    I18nRef unlockHint);
public readonly record struct SpaceshipCharSkillList(int maxSkillCount, SpaceshipCharSkill[] skillList);

public class SpaceshipCharSkillTable : DataTable<SpaceshipCharSkillTable, SpaceshipCharSkillList>;
