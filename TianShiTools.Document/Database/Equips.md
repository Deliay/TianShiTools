# Equips.cs Documentation

This file defines data structures and tables related to equipment (equips) in the game, including their unlock types, item data, packs, skills, suits, and attribute modifiers.

## Enums

### `EquipUnlockType`
Specifies how an equip item can be unlocked.

| Member | Value | Description |
|---|---|---|
| `DefaultUnlock` | 0 | Unlocked by default. |
| `AdventureLevel` | 1 | Unlocked by reaching a certain adventure level. |
| `EquipFormulaChest` | 2 | Unlocked from an equip formula chest. |
| `DomainShop` | 3 | Unlocked from the domain shop. |

### `EquipPartType`
Specifies the part of the body where an equip can be worn.

| Member | Value | Description |
|---|---|---|
| `Body` | 0 | Equip for the body. |
| `Hand` | 1 | Equip for the hand. |
| `EDC` | 2 | Every Day Carry equip. |

## Structs

### `EquipItemData`
Contains data for an equip item.

| Field | Type | Description |
|---|---|---|
| `autoCheckNotInFight` | `bool` | Automatically check if not in combat. |
| `castTime` | `double` | Casting time of the equip's ability. |
| `chargeCount` | `int` | Number of charges. |
| `checkTarget` | `int` | Target check type. |
| `condParams` | `string[]` | Parameters for conditions. |
| `condType` | `int` | Type of condition. |
| `cooldown` | `double` | Cooldown duration. |
| `equipDesc` | `I18nRef` | Localized description of the equip. |
| `equipExtraDesc` | `I18nRef` | Localized extra description of the equip. |
| `itemId` | `string` | Unique identifier for the item. |
| `levelUpChargeCount` | `int` | Charges gained on level up. |
| `levelUpRecoverUpperCount` | `int` | Upper limit of recovery count on level up. |
| `recoverTime` | `double` | Recovery time. |
| `recoverUpperCount` | `int` | Upper limit of recovery count. |
| `toMainCharCount` | `int` | Count for main character. |
| `useTarget` | `int` | Target for use. |

### `EquipPack`
Represents a pack of equips.

| Field | Type | Description |
|---|---|---|
| `iconId` | `string` | Icon ID for the pack. |
| `isSuit` | `bool` | Indicates if the pack is a suit. |
| `name` | `I18nRef` | Localized name of the pack. |
| `packId` | `string` | Unique identifier for the pack. |
| `sortId` | `int` | Sort order for the pack. |

### `EquipSkill`
Represents a skill associated with an equip suit.

| Field | Type | Description |
|---|---|---|
| `equipCnt` | `int` | Number of equips required for the skill. |
| `skillID` | `string` | Unique identifier for the skill. |
| `skillLv` | `int` | Level of the skill. |
| `suitID` | `string` | Unique identifier for the suit. |
| `suitLogoName` | `string` | Logo name of the suit. |
| `suitName` | `I18nRef` | Localized name of the suit. |

### `EquipSuit`
Represents an equip suit, which is a collection of equips.

| Field | Type | Description |
|---|---|---|
| `equipList` | `string[]` | List of equip IDs in the suit. |
| `list` | `EquipSkill[]` | List of skills provided by the suit. |

### `EquipDisplayAttributeModifierData`
Represents attribute modifier data for display purposes.

| Field | Type | Description |
|---|---|---|
| `attrIndex` | `int` | Index of the attribute. |
| `attrType` | `AttributeType` | Type of the attribute. |
| `attrValue` | `double` | Value of the attribute. |
| `compositeAttr` | `string` | Composite attribute. |
| `enhanceGuaranteeTimesRuleId` | `string` | Rule ID for enhance guarantee times. |
| `enhancedAttrIndex` | `int` | Index of the enhanced attribute. |
| `enhancedAttrValues` | `double[]` | Values of the enhanced attribute. |
| `modifierType` | `ModifierType` | Type of the modifier. |

| Method | Description |
|---|---|
| `ToAttributeModifier()` | Converts to an `AttributeModifier` object. |

### `EquipAttributeModifier`
Represents an attribute modifier for equips.

| Field | Type | Description |
|---|---|---|
| `attrIndex` | `int` | Index of the attribute. |
| `attrType` | `AttributeType` | Type of the attribute. |
| `attrValues` | `double[]` | Values of the attribute. |
| `modifierType` | `ModifierType` | Type of the modifier. |
| `modifyAttributeType` | `ModifyAttributeType` | Type of attribute modification. |

### `Equip`
Represents a single equip item with its attributes and properties.

| Field | Type | Description |
|---|---|---|
| `displayAttrModifiers` | `EquipDisplayAttributeModifierData[]` | Display attribute modifiers. |
| `displayBaseAttrModifier` | `EquipDisplayAttributeModifierData` | Base display attribute modifier. |
| `domainId` | `string` | Domain ID. |
| `equipAttrModifiers` | `EquipAttributeModifier[]` | Equip attribute modifiers. |
| `itemId` | `string` | Unique identifier for the item. |
| `minWearLv` | `int` | Minimum wear level. |
| `partType` | `EquipPartType` | Type of equip part. |
| `suitID` | `string` | Unique identifier for the suit. |

## Classes

### `EquipItemTable`
A `DataTable` for `EquipItemData`.

### `EquipPackTable`
A `DataTable` for `EquipPack`.

### `EquipSuitTable`
A `DataTable` for `EquipSuit`.

### `EquipTable`
A `DataTable` for `Equip`.
