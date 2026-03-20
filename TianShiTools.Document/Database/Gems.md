# Gems.cs Documentation

This file defines data structures and tables related to gems, including their types, data, and tags.

## Enums

### `GemTermType`
Specifies the type of gem term.

| Member | Value | Description |
|---|---|---|
| `PrimAttrTerm` | 0 | Primary attribute term. |
| `SecAttrTerm` | 1 | Secondary attribute term. |
| `SkillTerm` | 2 | Skill term. |

## Structs

### `GemData`
Represents the data for a gem.

| Field | Type | Description |
|---|---|---|
| `gemTermId` | `string` | ID of the gem term. |
| `isSkillTerm` | `bool` | Indicates if it's a skill term. |
| `sortOrder` | `int` | Sort order for the gem. |
| `tagDesc` | `I18nRef` | Localized description of the tag. |
| `tagIcon` | `string` | Icon for the tag. |
| `tagId` | `string` | Unique identifier for the tag. |
| `tagName` | `I18nRef` | Localized name of the tag. |
| `termType` | `GemTermType` | Type of the gem term. |

## Classes

### `GemTable`
A `DataTable` for `GemData`.

### `GemTagIdTable`
A `DataTable` for `string` (representing gem tag IDs).
