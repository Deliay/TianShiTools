namespace TianShiTools.Database.Endfield.Data;


public readonly record struct ConditionParameter(
    int realType,
    bool[]? valueBoolList,
    double[]? valueFloatList,
    int[]? valueIntList,
    string[]? valueStringList,
    int valueType,
    object? valueVector3
);

public readonly record struct ActivityCondition(
    int compareOperator,
    string conditionId,
    int conditionType,
    I18nRef desc,
    string jumpId,
    ConditionParameter[] parameters,
    int progressToCompare,
    I18nRef tips
);

public enum ActivityType
{
    Basic = 1,
    Checkin = 2,
    LevelRewards = 3,
    PhotoTaking = 4,
    GlobalEffect = 5,
    BeginnerGachaPool = 6,
    NormalChallenge = 7,
    HighDifficultyChallenge = 8,
    CharacterTrial = 9,
    Reflow = 11,
    NameUnknownItemSubmission = 12,
    VersionGuide = 13,
}

public readonly record struct ActivityData(
    string bgImg,
    int bubbleSortId,
    I18nRef bubbleText,
    string bubbleType,
    ActivityCondition[] conditions,
    I18nRef desc,
    string detailJumpId,
    string id,
    bool immediateClose,
    string instructionId,
    string introMissionJumpId,
    string introMissionQuestId,
    I18nRef name,
    string panelId,
    bool popUpOnlyOnce,
    string popUpPanelId,
    int popUpSortId,
    string redDotName,
    string rewardId,
    bool showRewardCnt,
    int sortId,
    string tabImg,
    string tabImgColor,
    bool tabImgGender,
    string[] tagIds,
    ActivityType type
);

public class ActivityTable : DataTable<ActivityTable, ActivityData>;

public class ActivityTagTable : DataTable<ActivityTagTable, ActivityTag>;

public readonly record struct ActivityTag(I18nRef name, string tagId);

public readonly record struct ActivityStageData(
    I18nRef desc,
    string levelId,
    string mapJumpId,
    string missionId,
    I18nRef name,
    string questId,
    string rankRelatedId,
    string rewardId,
    int sortId,
    int timeOffset
);

public readonly record struct ActivityConditionalMultiStageTableData(
    string activityId,
    Dictionary<string, ActivityStageData> stageList
);

public class ActivityConditionalMultiStageTable : DataTable<ActivityConditionalMultiStageTable,
    ActivityConditionalMultiStageTableData>
{
    
}

public readonly record struct SubmitValueParameter(
    int realType,
    bool[]? valueBoolList,
    double[]? valueFloatList,
    int[]? valueIntList,
    string[]? valueStringList,
    int valueType,
    int? valueVector3
);

public readonly record struct SubmitParamData(
    SubmitValueParameter[] paramList,
    int type
);

public readonly record struct SubmitItemData(
    I18nRef desc,
    I18nRef hintDes,
    string icon,
    I18nRef name,
    SubmitParamData[] paramData,
    I18nRef selectHintDes,
    string submitId
);

public class SubmitItem : DataTable<SubmitItem, SubmitItemData>;

public readonly record struct CheckInRewardStage(
    string activityId,
    string charId,
    int day,
    bool isKeyReward,
    bool isPopup,
    string rewardId,
    string rewardImg,
    I18nRef rewardName,
    string weaponId);

public readonly record struct CheckInReward(CheckInRewardStage[] stageList);

public class CheckInRewardTable : DataTable<CheckInRewardTable, CheckInReward>;

public readonly record struct ActivityCharTrialData(
    string activityId,
    string bgRolePath,
    I18nRef desc,
    string dungeonBgPath,
    string dungeonId,
    string jumpId,
    string rewardId,
    int sortId);

public class ActivityCharTrial : DataTable<ActivityCharTrial, ActivityCharTrialData>;

public readonly record struct ActivityGameEntranceGame(
    string gameId,
    int sortId,
    int timeOffset);

public readonly record struct ActivityGameEntranceGameList(ActivityGameEntranceGame[] gameList);

public class ActivityGameEntranceGameTable : DataTable<ActivityGameEntranceGameTable, ActivityGameEntranceGameList>;

public readonly record struct ActivityGameEntranceSeries(
    string achieveId,
    string bgImg,
    string bgPrefab,
    I18nRef name,
    int sortId);

public readonly record struct ActivityGameEntranceSeriesMap(
    string introMissionId,
    Dictionary<string, ActivityGameEntranceSeries> seriesMap);

public class ActivityGameEntranceSeriesTable : DataTable<ActivityGameEntranceSeriesTable, ActivityGameEntranceSeriesMap>;
