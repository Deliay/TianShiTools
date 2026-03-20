# BattlePass.cs Documentation

This file defines data structures and tables related to the Battle Pass system, including season data, tasks, conditions, and task groups.

## Structs

### `BattlePassSeasonTableData`
Represents data for a Battle Pass season.

| Field | Type | Description |
|---|---|---|
| `bannerPresetId` | `string` | ID of the banner preset. |
| `bussinessCardId` | `string` | ID of the business card. |
| `id` | `string` | Unique identifier for the season. |
| `levelGroupId` | `string` | ID of the level group. |
| `maxLevel` | `int` | Maximum level for the season. |
| `name` | `I18nRef` | Localized name of the season. |
| `originiumHintRewardId` | `string` | Reward ID for originium hint. |
| `originiumPreviewGroupId` | `string` | Preview group ID for originium. |
| `ovrLvRewardGroupId` | `string` | Reward group ID for over-level. |
| `payHintRewardId` | `string` | Reward ID for pay hint. |
| `payPreviewGroupId` | `string` | Preview group ID for pay. |
| `shortName` | `I18nRef` | Localized short name of the season. |
| `weaponBoxId` | `string` | ID of the weapon box. |

### `BattlePassTaskTableData`
Represents data for a Battle Pass task.

| Field | Type | Description |
|---|---|---|
| `addexp` | `int` | Experience added by the task. |
| `conditionIds` | `List<string>` | List of condition IDs for the task. |
| `defaultEnable` | `bool` | Indicates if the task is enabled by default. |
| `forecastTipId` | `string` | Forecast tip ID. |
| `formatType` | `bool` | Format type. |
| `groupId` | `string` | Group ID the task belongs to. |
| `jumpId` | `string` | Jump ID. |
| `name` | `I18nRef` | Localized name of the task. |
| `opType` | `int` | Operation type. |
| `sortId` | `int` | Sort order for the task. |
| `taskId` | `string` | Unique identifier for the task. |

### `ActivitySubmitFoodTableData`
Represents data for submitting food in an activity.

| Field | Type | Description |
|---|---|---|
| `name` | `I18nRef` | Localized name of the food. |
| `noteDesc` | `I18nRef` | Localized note description. |
| `showImg` | `string` | Image to show. |
| `stageId` | `string` | Stage ID. |
| `submitDesc` | `I18nRef` | Localized submit description. |
| `submitItemId` | `string` | ID of the item to submit. |
| `tipManualCraftId` | `string` | Tip for manual craft ID. |
| `unlockShow` | `bool` | Indicates if unlock should be shown. |

### `BattlePassConditionTableData`
Represents data for a Battle Pass condition.

| Field | Type | Description |
|---|---|---|
| `conditionId` | `string` | Unique identifier for the condition. |
| `progressToCompare` | `int` | Progress value to compare against. |

### `BattlePassTaskGroupTableData`
Represents data for a Battle Pass task group.

| Field | Type | Description |
|---|---|---|
| `groupId` | `string` | Unique identifier for the group. |
| `isDefault` | `bool` | Indicates if it's a default group. |
| `labelId` | `string` | Label ID. |
| `name` | `I18nRef` | Localized name of the group. |
| `sortId` | `int` | Sort order for the group. |

### `BattlePassTaskLabelTableData`
Represents data for a Battle Pass task label.

| Field | Type | Description |
|---|---|---|
| `groupId` | `string` | Group ID the label belongs to. |
| `isDefault` | `bool` | Indicates if it's a default label. |
| `labelId` | `string` | Unique identifier for the label. |
| `name` | `I18nRef` | Localized name of the label. |
| `sortId` | `int` | Sort order for the label. |

## Classes

### `BattlePassSeasonTable`
A `DataTable` for `BattlePassSeasonTableData`.

### `BattlePassTaskTable`
A `DataTable` for `BattlePassTaskTableData`.

| Method | Description |
|---|---|
| `GetTasks(BattlePassTaskGroupTableData group)` | Retrieves tasks belonging to a specific group, ordered by `sortId`. |

### `ActivitySubmitFoodTable`
A `DataTable` for `ActivitySubmitFoodTableData`.

### `BattlePassConditionTable`
A `DataTable` for `BattlePassConditionTableData`.

### `BattlePassTaskGroupTable`
A `DataTable` for `BattlePassTaskGroupTableData`.

| Method | Description |
|---|---|
| `GetSeasonGroups(BattlePassSeasonTableData season)` | Retrieves task groups for a specific season, ordered by `sortId`. |

### `BattlePassTaskLabelTable`
A `DataTable` for `BattlePassTaskLabelTableData`.
