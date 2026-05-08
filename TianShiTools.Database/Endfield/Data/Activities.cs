using System.Text.Json;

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

public readonly record struct ActivityAchievementData(
    string achievementId);

public class ActivityAchievementDataTable : DataTable<ActivityAchievementDataTable, ActivityAchievementData>;

public readonly record struct ActivityBannerData(
    string bannerId,
    int bannerType,
    string corrSysId,
    string image,
    int index,
    string jumpId);

public class ActivityBannerTable : DataTable<ActivityBannerTable, ActivityBannerData>;

public readonly record struct ActivityBenefitsStage(
    string benefitId,
    string bigRewardId,
    I18nRef bigRewardStatement,
    I18nRef desc,
    string iconId,
    string jumpId,
    string[] rewardIdList,
    int sortId,
    I18nRef title);

public readonly record struct ActivityBenefitsData(
    ActivityBenefitsStage[] stageList);

public class ActivityBenefitsTable : DataTable<ActivityBenefitsTable, ActivityBenefitsData>;

public class ActivityConst : DataTable<ActivityConst, JsonElement>;

public readonly record struct ActivityCleaningStageData(
    string img);

public class ActivityCleaningStageDataTable : DataTable<ActivityCleaningStageDataTable, ActivityCleaningStageData>;

public readonly record struct ActivityConditionalMultiStageConditionData(
    ActivityCondition[] conditionList);

public class ActivityConditionalMultiStageConditionTable : DataTable<ActivityConditionalMultiStageConditionTable, ActivityConditionalMultiStageConditionData>;

public readonly record struct ActivityConditionalMultiStageGlobalData(
    string activityId,
    string finaleMissionId,
    string introMissionId,
    I18nRef timeTipsDesc,
    int type);

public class ActivityConditionalMultiStageGlobalTable : DataTable<ActivityConditionalMultiStageGlobalTable, ActivityConditionalMultiStageGlobalData>;

public readonly record struct ActivityConditionalMultiStageCompleteConditionData(
    ActivityCondition[] conditionList);

public class ActivityConditionalMultiStageCompleteConditionTable : DataTable<ActivityConditionalMultiStageCompleteConditionTable, ActivityConditionalMultiStageCompleteConditionData>;

public readonly record struct ActivityConditionalMultiStageStageToActivityData(
    string activityId,
    I18nRef desc,
    string rewardId,
    string stageId);

public class ActivityConditionalMultiStageStageToActivityTable : DataTable<ActivityConditionalMultiStageStageToActivityTable, ActivityConditionalMultiStageStageToActivityData>;

public readonly record struct ActivityHighDifficultyData(
    string bgNode);

public class ActivityHighDifficultyTable : DataTable<ActivityHighDifficultyTable, ActivityHighDifficultyData>;

public readonly record struct ActivityHighDifficultySpecialStageData(
    string bgName);

public class ActivityHighDifficultySpecialStageTable : DataTable<ActivityHighDifficultySpecialStageTable, ActivityHighDifficultySpecialStageData>;

public readonly record struct ActivityLevelRewardStage(
    string activityId,
    ActivityCondition[] conditions,
    string rewardId,
    int stageId,
    string stageStrId);

public readonly record struct ActivityLevelRewardsData(
    ActivityLevelRewardStage[] stageList);

public class ActivityLevelRewardsTable : DataTable<ActivityLevelRewardsTable, ActivityLevelRewardsData>;

public readonly record struct NpcRankInfo(
    string headIcon,
    I18nRef name,
    string rankRelatedId,
    double rankValue,
    string topicId);

public readonly record struct ActivityRankInfoData(
    bool isIncremental,
    Dictionary<string, NpcRankInfo> npcRankInfo,
    string rankRelatedId,
    int rankValueStyleType);

public class ActivityRankInfoTable : DataTable<ActivityRankInfoTable, ActivityRankInfoData>;

public readonly record struct ActivitySnapshotChallengeData(
    string completeImg,
    I18nRef completeStoryDesc,
    string missionId,
    string normalImg,
    I18nRef normalStoryDesc,
    string stageId);

public class ActivitySnapshotChallengeTable : DataTable<ActivitySnapshotChallengeTable, ActivitySnapshotChallengeData>;

public readonly record struct ActivitySnapshotChallengeMainData(
    string activityId,
    string mainPrefabName);

public class ActivitySnapshotChallengeMainTable : DataTable<ActivitySnapshotChallengeMainTable, ActivitySnapshotChallengeMainData>;

public readonly record struct ActivityGlobalEffectData(
    string[] globalEffectIds);

public class ActivityGlobalEffectTable : DataTable<ActivityGlobalEffectTable, ActivityGlobalEffectData>;

public readonly record struct ActivityVersionGuideData(
    string prefabName);

public class ActivityVersionGuideTable : DataTable<ActivityVersionGuideTable, ActivityVersionGuideData>;

public readonly record struct ActivityVersionGuideStageCondition(
    string conditionId,
    int progressToCompare);

public readonly record struct ActivityVersionGuideStage(
    string activityId,
    ActivityVersionGuideStageCondition conditions,
    I18nRef desc,
    string mapJumpId,
    string rewardId,
    int sortId,
    string stageId);

public readonly record struct ActivityVersionGuideStageData(
    ActivityVersionGuideStage[] stageList);

public class ActivityVersionGuideStageTable : DataTable<ActivityVersionGuideStageTable, ActivityVersionGuideStageData>;

public readonly record struct ActivityWeeklyTaskData(
    string activityId,
    I18nRef desc,
    double displayFactor,
    string jumpId,
    int progressToCompare,
    int score,
    int sortId,
    string taskId);

public class ActivityWeeklyTaskTable : DataTable<ActivityWeeklyTaskTable, ActivityWeeklyTaskData>;

public readonly record struct WeeklyTaskMileStone(
    string rewardId,
    int score);

public readonly record struct ActivityWeeklyTaskMileStoneData(
    Dictionary<string, WeeklyTaskMileStone> mileStones);

public class ActivityWeeklyTaskMileStoneTable : DataTable<ActivityWeeklyTaskMileStoneTable, ActivityWeeklyTaskMileStoneData>;

public readonly record struct ActivityDungeonStateData(
    string activityStage,
    int lv,
    string showState);

public class ActivityDungeonState : DataTable<ActivityDungeonState, ActivityDungeonStateData>;

public readonly record struct ActivityWebData(
    bool disableAudio,
    string jumpId);

public class ActivityWebTable : DataTable<ActivityWebTable, ActivityWebData>;

public readonly record struct ActivityArknightsBirthMultiStageData(
    string centerPanelId,
    I18nRef desc,
    bool isVisible,
    string jumpId,
    string popupPanelId,
    string rewardItemId);

public class ActivityArknightsBirthMultiStageTable : DataTable<ActivityArknightsBirthMultiStageTable, ActivityArknightsBirthMultiStageData>;

public readonly record struct ActivityCharacterGuideLineData(
    string bgNode);

public class ActivityCharacterGuideLineTable : DataTable<ActivityCharacterGuideLineTable, ActivityCharacterGuideLineData>;

public readonly record struct ActivityLimitedFormulaStageData(
    I18nRef completeDesc,
    string completeJumpId,
    I18nRef completeTips,
    I18nRef completeTitle,
    I18nRef incompleteDesc,
    string incompleteJumpId,
    I18nRef incompleteTips);

public readonly record struct ActivityLimitedFormulaShopLockData(
    I18nRef lockToast,
    int unlockTimeOffset);

public readonly record struct ActivityLimitedFormulaData(
    string activityId,
    Dictionary<string, ActivityLimitedFormulaShopLockData> activityShopLockList,
    Dictionary<string, ActivityLimitedFormulaStageData> activityStageList,
    string endStageId,
    string moneyId,
    string shopGroupId,
    string[] timeLimitFormula,
    string[] timeLimitItem);

public class ActivityLimitedFormulaTable : DataTable<ActivityLimitedFormulaTable, ActivityLimitedFormulaData>;

public readonly record struct ActivityTradeItem(
    string itemId,
    int moneyCount);

public readonly record struct ActivitySettlementData(
    Dictionary<string, ActivityTradeItem> tradeList);

public readonly record struct ActivityLimitedFormulaSettlementData(
    Dictionary<string, ActivitySettlementData> settlementList);

public class ActivityLimitedFormulaSettlementTable : DataTable<ActivityLimitedFormulaSettlementTable, ActivityLimitedFormulaSettlementData>;

public readonly record struct ActivityCultivationRefundStageData(
    string activityId,
    string jumpId,
    I18nRef name,
    string rewardId,
    int sortId,
    string stageGroupId);

public class ActivityCultivationRefundStageTable : DataTable<ActivityCultivationRefundStageTable, ActivityCultivationRefundStageData>;

public readonly record struct ActivitySubmitTextData(
    string activityName,
    I18nRef foodLockedText,
    I18nRef foodLockedToast,
    I18nRef foodNoteLockedtText,
    I18nRef foodNoteLockedtToast);

public class ActivitySubmitTextTable : DataTable<ActivitySubmitTextTable, ActivitySubmitTextData>;

public readonly record struct AdventureActivityData(
    string bgImg,
    string bgNodeColor,
    string decoImg,
    string id,
    I18nRef name,
    string[] rewardList,
    string titleImg,
    string type);

public class AdventureActivityDataTable : DataTable<AdventureActivityDataTable, AdventureActivityData>;

public readonly record struct DailyActivationRewardData(
    int activation,
    int id,
    string rewardId);

public class DailyActivationRewardTable : DataTable<DailyActivationRewardTable, DailyActivationRewardData>;

public readonly record struct PsActivityTask(
    string activityId,
    string endMissionId,
    string objectId,
    string startMissionId);

public readonly record struct PsActivityData(
    PsActivityTask[] activityTasks,
    string objectId);

public class PsActivityTable : DataTable<PsActivityTable, PsActivityData>;

public readonly record struct TimeRange(
    string openTime,
    string closeTime
);

public readonly record struct TimeRangeData(
    TimeRange[] timeRangeList
);

public class TimeRangeTable : DataTable<TimeRangeTable, TimeRangeData>;
