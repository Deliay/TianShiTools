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
    int type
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
