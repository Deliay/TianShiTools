# Misc.cs Documentation

This file contains miscellaneous data structures and tables, including a dictionary for string IDs and numbers, an enum for icon background types, and data for system jump tables.

## Enums

### `IconBgType`
Defines various types of icon backgrounds, often corresponding to damage types or elements.

| Member | Value | Description |
|---|---|---|
| `Physical` | 0 | Physical damage type. |
| `Fire` | 2 | Fire damage type. |
| `Pulse` | 3 | Pulse damage type. |
| `Cryst` | 4 | Crystal damage type. |
| `Natural` | 6 | Natural damage type. |

## Structs

### `StrIdNumDic`
A struct wrapping a dictionary that maps string IDs to integer numbers.

| Field | Type | Description |
|---|---|---|
| `dic` | `Dictionary<string, int>` | The dictionary containing string IDs and their corresponding integer values. |

### `SystemJumpTableData`
Represents data for a system jump table, used for navigation or linking to different parts of the game system.

| Field | Type | Description |
|---|---|---|
| `bindSystem` | `int` | The system to which this entry is bound. |
| `desc` | `I18nRef` | Localized description of the jump. |
| `iconId` | `string` | Icon ID for the jump. |
| `id` | `string` | Unique identifier for the jump entry. |
| `phaseArgs` | `string` | Arguments for the target phase. |
| `phaseId` | `string` | ID of the target phase. |

## Classes

### `StrIdNumTable`
A `DataTable` for `StrIdNumDic`.

### `SystemJumpTable`
A `DataTable` for `SystemJumpTableData`.
