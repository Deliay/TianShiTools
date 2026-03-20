# Skills.cs Documentation

This file defines data structures and tables related to skills, including their cost types, patch data, and methods for retrieving skill information.

## Enums

### `SkillCostType`
Defines the types of resources required to use a skill.

| Member | Value | Description |
|---|---|---|
| `UltimateSp` | 0 | Ultimate Skill Points. |
| `Atb` | 1 | Attribute points. |

## Structs

### `SkillPatchData`
Represents a specific patch or version of a skill's data, typically associated with a skill level.

| Field | Type | Description |
|---|---|---|
| `blackboard` | `AttributeBlackboard[]` | Array of attribute blackboards. |
| `coolDown` | `double` | Cooldown duration of the skill. |
| `costType` | `SkillCostType` | Type of resource required to use the skill. |
| `costValue` | `double` | Value of the resource required. |
| `description` | `I18nRef` | Localized description of the skill. |
| `iconBgType` | `IconBgType` | Background type for the skill icon. |
| `iconId` | `string` | Icon ID for the skill. |
| `level` | `int` | Level of the skill. |
| `maxChargeTime` | `int` | Maximum charge time for the skill. |
| `skillId` | `string` | Unique identifier for the skill. |
| `skillName` | `I18nRef` | Localized name of the skill. |
| `subDescList` | `string[]` | List of sub-descriptions. |
| `subDescNameList` | `I18nRef[]` | List of localized sub-description names. |
| `tagId` | `string` | Tag ID for the skill. |

### `SkillData`
Contains a bundle of `SkillPatchData` for different skill levels.

| Method | Description |
|---|---|
| `GetPatchData(SkillLevelBound bound, int extraSkillLevel)` | Retrieves skill patch data based on level bounds and extra skill level. |
| `GetBlankData()` | Retrieves the skill patch data for the base level (level 1). |
| `GetMaxData()` | Retrieves the skill patch data for the maximum level. |
| `GetPatchByLevel(int level)` | Retrieves skill patch data for a specific level. |

## Classes

### `SkillPatchTable`
A `DataTable` for `SkillData`.
