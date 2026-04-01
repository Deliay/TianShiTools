namespace TianShiTools.Database.Endfield.Data;

public readonly record struct DungeonTableData(
    int costStamina,
    string customRewardId,
    string domainId,
    string dungeonCategory,
    I18nRef dungeonDesc,
    string dungeonId,
    string dungeonImg,
    I18nRef dungeonLevelDesc,
    I18nRef dungeonName,
    string dungeonPicPath,
    string dungeonSeriesId,
    List<string> enemyIds,
    List<int> enemyLevels,
    I18nRef extraGoalDesc,
    string extraRewardId,
    I18nRef featureDesc,
    string firstPassRewardId,
    bool forceIgnoreFeaturePopup,
    int hunterModeCostStamina,
    string hunterModeRewardId,
    string levelId,
    I18nRef mainGoalDesc,
    bool needShowPass,
    string previewCharTeamId,
    int recommendLv,
    string relatedCharId,
    string rewardId,
    string sceneId,
    int sortId,
    I18nRef tabGroupName,
    bool unlockSpCond
);

public class DungeonTable : DataTable<DungeonTable, DungeonTableData>;
