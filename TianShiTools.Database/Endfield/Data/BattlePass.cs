namespace TianShiTools.Database.Endfield.Data;

public readonly record struct BattlePassSeasonTableData(
    string bannerPresetId,
    string bussinessCardId,
    string id,
    string levelGroupId,
    int maxLevel,
    I18nRef name,
    string originiumHintRewardId,
    string originiumPreviewGroupId,
    string ovrLvRewardGroupId,
    string payHintRewardId,
    string payPreviewGroupId,
    I18nRef shortName,
    string weaponBoxId
);

public class BattlePassSeasonTable : DataTable<BattlePassSeasonTable, BattlePassSeasonTableData>;

public readonly record struct BattlePassTaskTableData(
    int addexp,
    List<string> conditionIds,
    bool defaultEnable,
    string forecastTipId,
    bool formatType,
    string groupId,
    string jumpId,
    I18nRef name,
    int opType,
    int sortId,
    string taskId
);

public class BattlePassTaskTable : DataTable<BattlePassTaskTable, BattlePassTaskTableData>
{
    public IEnumerable<BattlePassTaskTableData> GetTasks(BattlePassTaskGroupTableData group)
    {
        return base.Values
            .Where(t => t.groupId == group.groupId)
            .OrderBy(t => t.sortId);
    }
}

public readonly record struct ActivitySubmitFoodTableData(
    I18nRef name,
    I18nRef noteDesc,
    string showImg,
    string stageId,
    I18nRef submitDesc,
    string submitItemId,
    string tipManualCraftId,
    bool unlockShow
);

public class ActivitySubmitFoodTable : DataTable<ActivitySubmitFoodTable, ActivitySubmitFoodTableData>;

public readonly record struct BattlePassConditionTableData(
    string conditionId,
    int progressToCompare
);

public class BattlePassConditionTable : DataTable<BattlePassConditionTable, BattlePassConditionTableData>;

public readonly record struct BattlePassTaskGroupTableData(
    string groupId,
    bool isDefault,
    string labelId,
    I18nRef name,
    int sortId
);

public class BattlePassTaskGroupTable : DataTable<BattlePassTaskGroupTable, BattlePassTaskGroupTableData>
{
    public IEnumerable<BattlePassTaskGroupTableData> GetSeasonGroups(BattlePassSeasonTableData season)
    {
        return base.Values.Where(g => g.groupId.StartsWith(season.id)).OrderBy(g => g.sortId);
    }
}

public readonly record struct BattlePassTaskLabelTableData(
    string groupId,
    bool isDefault,
    string labelId,
    I18nRef name,
    int sortId
);

public class BattlePassTaskLabelTable : DataTable<BattlePassTaskLabelTable, BattlePassTaskLabelTableData>
{
}

public readonly record struct BattlePassLevelInfo(
    int buyHintType,
    string freeRewardId,
    bool isMilestone,
    bool isRecurring,
    int level,
    int levelExp,
    string originiumRewardId,
    string payRewardId
);

public readonly record struct BattlePassLevelGroupData(
    string? levelGroupId,
    Dictionary<string, BattlePassLevelInfo> levelInfos
);

public class BattlePassLevelTable : DataTable<BattlePassLevelTable, BattlePassLevelGroupData>;

public class BattlePassOverrideLevelTable : DataTable<BattlePassOverrideLevelTable, BattlePassLevelGroupData>;
