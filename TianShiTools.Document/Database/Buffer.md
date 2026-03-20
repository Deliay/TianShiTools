# Buffer.cs Documentation

This file contains data structures and tables related to buffs and global effects in the game, specifically for Ether Submit functionalities.

## Structs

### `EtherSubmitBuffShow`
Represents the display information for an Ether Submit buff.

| Field | Type | Description |
|---|---|---|
| `effectContentText` | `I18nRef` | Localized text content of the effect. |
| `effectFlagLevel` | `int` | Level of the effect flag. |
| `effectFlagType` | `string` | Type of the effect flag. |
| `effectIcon` | `string` | Icon for the effect. |
| `effectLevelText` | `I18nRef` | Localized text for the effect level. |
| `effectSubIcon` | `string` | Sub-icon for the effect. |
| `effectTitle` | `I18nRef` | Localized title of the effect. |

### `EtherSubmitGlobalEffect`
Represents a global effect triggered by Ether Submit.

| Field | Type | Description |
|---|---|---|
| `blackboard` | `AttributeBlackboard[]` | Array of attribute blackboards. |
| `dp1` | `int` | Data point 1. |
| `effectType` | `EffectType` | Type of the global effect. |

## Enums

### `EffectType`
Defines various types of effects.

| Member | Value | Description |
|---|---|---|
| `AddDropRate` | 1 | Increases drop rate. |
| `StaminaReduce` | 2 | Reduces stamina consumption. |
| `AddBuff` | 3 | Adds a buff. |
| `AddGlobalBuff` | 4 | Adds a global buff. |

## Classes

### `EtherSubmitBuffShowTable`
A `DataTable` for `EtherSubmitBuffShow`.

### `EtherSubmitGlobalEffectTable`
A `DataTable` for `EtherSubmitGlobalEffect`.
