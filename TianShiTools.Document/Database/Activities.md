# Activities.cs Documentation

This file defines data structures and tables related to in-game activities, including their conditions, general data, tags, stages, and item submission parameters.

## Structs

### `ConditionParameter`
Represents a parameter for an activity condition, supporting various data types.

| Field | Type | Description |
|---|---|---|
| `realType` | `int` | The real type of the parameter. |
| `valueBoolList` | `bool[]?` | List of boolean values. |
| `valueFloatList` | `double[]?` | List of float values. |
| `valueIntList` | `int[]?` | List of integer values. |
| `valueStringList` | `string[]?` | List of string values. |
| `valueType` | `int` | The type of the value. |
| `valueVector3` | `object?` | A Vector3 value (can be null). |

### `ActivityCondition`
Defines a condition that must be met for an activity.

| Field | Type | Description |
|---|---|---|
| `compareOperator` | `int` | Operator used for comparison (e.g., equals, greater than). |
| `conditionId` | `string` | Unique identifier for the condition. |
| `conditionType` | `int` | Type of the condition. |
| `desc` | `I18nRef` | Localized description of the condition. |
| `jumpId` | `string` | ID for jumping to related content. |
| `parameters` | `ConditionParameter[]` | Array of parameters for the condition. |
| `progressToCompare` | `int` | Progress value to compare against. |
| `tips` | `I18nRef` | Localized tips for the condition. |

### `ActivityData`
Contains general data and configuration for an activity.

| Field | Type | Description |
|---|---|---|
| `bgImg` | `string` | Background image ID. |
| `bubbleSortId` | `int` | Sort ID for the bubble. |
| `bubbleText` | `I18nRef` | Localized text for the bubble. |
| `bubbleType` | `string` | Type of the bubble. |
| `conditions` | `ActivityCondition[]` | Array of conditions for the activity. |
| `desc` | `I18nRef` | Localized description of the activity. |
| `detailJumpId` | `string` | ID for jumping to activity details. |
| `id` | `string` | Unique identifier for the activity. |
| `immediateClose` | `bool` | Indicates if the activity closes immediately. |
| `instructionId` | `string` | Instruction ID. |
| `introMissionJumpId` | `string` | ID for jumping to intro mission. |
| `introMissionQuestId` | `string` | ID for intro mission quest. |
| `name` | `I18nRef` | Localized name of the activity. |
| `panelId` | `string` | Panel ID. |
| `popUpOnlyOnce` | `bool` | Indicates if the pop-up shows only once. |
| `popUpPanelId` | `string` | Pop-up panel ID. |
| `popUpSortId` | `int` | Sort ID for the pop-up. |
| `redDotName` | `string` | Red dot name. |
| `rewardId` | `string` | Reward ID. |
| `showRewardCnt` | `bool` | Indicates if reward count should be shown. |
| `sortId` | `int` | Sort ID for the activity. |
| `tabImg` | `string` | Tab image ID. |
| `tabImgColor` | `string` | Tab image color. |
| `tabImgGender` | `bool` | Indicates if tab image is gender-specific. |
| `tagIds` | `string[]` | Array of tag IDs. |
| `type` | `int` | Type of the activity. |

### `ActivityTag`
Represents a tag for an activity.

| Field | Type | Description |
|---|---|---|
| `name` | `I18nRef` | Localized name of the tag. |
| `tagId` | `string` | Unique identifier for the tag. |

### `ActivityStageData`
Represents data for a stage within an activity.

| Field | Type | Description |
|---|---|---|
| `desc` | `I18nRef` | Localized description of the stage. |
| `levelId` | `string` | Level ID. |
| `mapJumpId` | `string` | ID for jumping to the map. |
| `missionId` | `string` | Mission ID. |
| `name` | `I18nRef` | Localized name of the stage. |
| `questId` | `string` | Quest ID. |
| `rankRelatedId` | `string` | Rank-related ID. |
| `rewardId` | `string` | Reward ID. |
| `sortId` | `int` | Sort ID for the stage. |
| `timeOffset` | `int` | Time offset. |

### `ActivityConditionalMultiStageTableData`
Represents data for an activity with conditional multi-stages.

| Field | Type | Description |
|---|---|---|
| `activityId` | `string` | Unique identifier for the activity. |
| `stageList` | `Dictionary<string, ActivityStageData>` | Dictionary of stage data, keyed by stage ID. |

### `SubmitValueParameter`
Represents a parameter for item submission, similar to `ConditionParameter`.

| Field | Type | Description |
|---|---|---|
| `realType` | `int` | The real type of the parameter. |
| `valueBoolList` | `bool[]?` | List of boolean values. |
| `valueFloatList` | `double[]?` | List of float values. |
| `valueIntList` | `int[]?` | List of integer values. |
| `valueStringList` | `string[]?` | List of string values. |
| `valueType` | `int` | The type of the value. |
| `valueVector3` | `int?` | A Vector3 value (can be null). |

### `SubmitParamData`
Represents submission parameter data.

| Field | Type | Description |
|---|---|---|
| `paramList` | `SubmitValueParameter[]` | Array of submission value parameters. |
| `type` | `int` | Type of the parameter data. |

### `SubmitItemData`
Represents data for an item that can be submitted in an activity.

| Field | Type | Description |
|---|---|---|
| `desc` | `I18nRef` | Localized description. |
| `hintDes` | `I18nRef` | Localized hint description. |
| `icon` | `string` | Icon ID. |
| `name` | `I18nRef` | Localized name. |
| `paramData` | `SubmitParamData[]` | Array of submission parameter data. |
| `selectHintDes` | `I18nRef` | Localized select hint description. |
| `submitId` | `string` | Unique identifier for the submit item. |

## Classes

### `ActivityTable`
A `DataTable` for `ActivityData`.

### `ActivityTagTable`
A `DataTable` for `ActivityTag`.

### `ActivityConditionalMultiStageTable`
A `DataTable` for `ActivityConditionalMultiStageTableData`.

### `SubmitItem`
A `DataTable` for `SubmitItemData`.
