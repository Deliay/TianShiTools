# Attributes.cs Documentation

This file defines various enumerations, structs, and classes related to attributes and their modifications within the game system. It covers attribute types, how they are displayed, and how they can be modified.

## Enums

### `AttributeType`
Defines a comprehensive list of attribute types used in the game.

| Member | Value | Description |
|---|---|---|
| `Level` | 0 | Character or item level. |
| `MaxHp` | 1 | Maximum Health Points. |
| `Atk` | 2 | Attack power. |
| `Def` | 3 | Defense. |
| `PhysicalDamageTakenScalar` | 4 | Scalar for physical damage taken. |
| `FireDamageTakenScalar` | 5 | Scalar for fire damage taken. |
| `PulseDamageTakenScalar` | 6 | Scalar for pulse damage taken. |
| `CrystDamageTakenScalar` | 7 | Scalar for crystal damage taken. |
| `Weight` | 8 | Weight attribute. |
| `CriticalRate` | 9 | Critical hit rate. |
| `CriticalDamageIncrease` | 10 | Increase in critical damage. |
| `Hatred` | 11 | Hatred generation. |
| `NormalAttackRange` | 12 | Range of normal attacks. |
| `MoveSpeedScalar` | 13 | Scalar for movement speed. |
| `TurnRateScalar` | 14 | Scalar for turn rate. |
| `AttackRate` | 15 | Attack rate. |
| `SkillCooldownScalar` | 16 | Scalar for skill cooldown. |
| `NormalAttackDamageIncrease` | 17 | Increase in normal attack damage. |
| `HpRecoveryPerSec` | 18 | Health recovery per second. |
| `HpRecoveryPerSecByMaxHpRatio` | 19 | Health recovery per second based on max HP ratio. |
| `MaxPoise` | 20 | Maximum poise. |
| `PoiseRecTime` | 21 | Poise recovery time. |
| `MaxUltimateSp` | 22 | Maximum ultimate skill points. |
| `DamageTakenScalarWithPoise` | 23 | Scalar for damage taken with poise. |
| `PoiseDamageTakenScalar` | 24 | Scalar for poise damage taken. |
| `PhysicalInflictionDamageScalar` | 25 | Scalar for physical infliction damage. |
| `PoiseDamageOutputScalar` | 26 | Scalar for poise damage output. |
| `BreakingAttackDamageTakenScalar` | 27 | Scalar for breaking attack damage taken. |
| `UltimateSkillDamageIncrease` | 28 | Increase in ultimate skill damage. |
| `HealOutputIncrease` | 29 | Increase in healing output. |
| `HealTakenIncrease` | 30 | Increase in healing taken. |
| `PoiseRecTimeScalar` | 31 | Scalar for poise recovery time. |
| `NormalSkillDamageIncrease` | 32 | Increase in normal skill damage. |
| `ComboSkillDamageIncrease` | 33 | Increase in combo skill damage. |
| `KnockDownTimeAddition` | 34 | Addition to knockdown time. |
| `FireBurstDamageIncrease` | 35 | Increase in fire burst damage. |
| `PulseBurstDamageIncrease` | 36 | Increase in pulse burst damage. |
| `CrystBurstDamageIncrease` | 37 | Increase in crystal burst damage. |
| `NaturalBurstDamageIncrease` | 38 | Increase in natural burst damage. |
| `Str` | 39 | Strength attribute. |
| `Agi` | 40 | Agility attribute. |
| `Wisd` | 41 | Wisdom attribute. |
| `Will` | 42 | Willpower attribute. |
| `LifeSteal` | 43 | Life steal percentage. |
| `UltimateSpGainScalar` | 44 | Scalar for ultimate skill point gain. |
| `AtbCostAddition` | 45 | Addition to attribute cost. |
| `SkillCooldownAddition` | 46 | Addition to skill cooldown. |
| `ComboSkillCooldownScalar` | 47 | Scalar for combo skill cooldown. |
| `NaturalDamageTakenScalar` | 48 | Scalar for natural damage taken. |
| `IgniteDamageScalar` | 49 | Scalar for ignite damage. |
| `PhysicalDamageIncrease` | 50 | Increase in physical damage. |
| `FireDamageIncrease` | 51 | Increase in fire damage. |
| `PulseDamageIncrease` | 52 | Increase in pulse damage. |
| `CrystDamageIncrease` | 53 | Increase in crystal damage. |
| `NaturalDamageIncrease` | 54 | Increase in natural damage. |
| `EtherDamageIncrease` | 55 | Increase in ether damage. |
| `FireAbnormalDamageIncrease` | 56 | Increase in fire abnormal damage. |
| `PulseAbnormalDamageIncrease` | 57 | Increase in pulse abnormal damage. |
| `CrystAbnormalDamageIncrease` | 58 | Increase in crystal abnormal damage. |
| `NaturalAbnormalDamageIncrease` | 59 | Increase in natural abnormal damage. |
| `EtherDamageTakenScalar` | 60 | Scalar for ether damage taken. |
| `DamageToBrokenUnitIncrease` | 61 | Increase in damage to broken units. |
| `WeaknessDmgScalar` | 62 | Scalar for weakness damage. |
| `ShelterDmgScalar` | 63 | Scalar for shelter damage. |
| `PhysicalEnhancedDmgIncrease` | 64 | Increase in physical enhanced damage. |
| `FireEnhancedDmgIncrease` | 65 | Increase in fire enhanced damage. |
| `PulseEnhancedDmgIncrease` | 66 | Increase in pulse enhanced damage. |
| `CrystEnhancedDmgIncrease` | 67 | Increase in crystal enhanced damage. |
| `NaturalEnhancedDmgIncrease` | 68 | Increase in natural enhanced damage. |
| `EtherEnhancedDmgIncrease` | 69 | Increase in ether enhanced damage. |
| `PhysicalVulnerableDmgIncrease` | 70 | Increase in physical vulnerable damage. |
| `FireVulnerableDmgIncrease` | 71 | Increase in fire vulnerable damage. |
| `PulseVulnerableDmgIncrease` | 72 | Increase in pulse vulnerable damage. |
| `CrystVulnerableDmgIncrease` | 73 | Increase in crystal vulnerable damage. |
| `NaturalVulnerableDmgIncrease` | 74 | Increase in natural vulnerable damage. |
| `EtherVulnerableDmgIncrease` | 75 | Increase in ether vulnerable damage. |
| `AtkIncreaseFactorFromStr` | 76 | Attack increase factor from Strength. |
| `AtkIncreaseFactorFromAgi` | 77 | Attack increase factor from Agility. |
| `AtkIncreaseFactorFromWisd` | 78 | Attack increase factor from Wisdom. |
| `AtkIncreaseFactorFromWill` | 79 | Attack increase factor from Willpower. |
| `PhysicalDmgResistScalar` | 80 | Scalar for physical damage resistance. |
| `NaturalDmgResistScalar` | 81 | Scalar for natural damage resistance. |
| `CrystDmgResistScalar` | 82 | Scalar for crystal damage resistance. |
| `PulseDmgResistScalar` | 83 | Scalar for pulse damage resistance. |
| `FireDmgResistScalar` | 84 | Scalar for fire damage resistance. |
| `EtherDmgResistScalar` | 85 | Scalar for ether damage resistance. |
| `SlowActionSpeedScalar` | 86 | Scalar for slow action speed. |
| `PhysicalAndSpellInflictionEnhance` | 87 | Enhancement for physical and spell infliction. |
| `ShieldOutputIncrease` | 88 | Increase in shield output. |
| `ShieldTakenIncrease` | 89 | Increase in shield taken. |
| `UnknownAttribute90` | 90 | Unknown attribute. |
| `UnknownAttribute91` | 91 | Unknown attribute. |
| `UnknownAttribute92` | 92 | Unknown attribute. |

### `ModifyAttributeType`
Defines types of attribute modifications.

| Member | Value | Description |
|---|---|---|
| `Specific` | 0 | Specific attribute modification. |

### `ModifierType`
Defines various types of modifiers that can be applied to attributes.

| Member | Value | Description |
|---|---|---|
| `Addition` | 0 | Adds a value to the attribute. |
| `Multiplier` | 1 | Multiplies the attribute value. |
| `FinalAddition` | 3 | Adds a value after all other calculations. |
| `FinalMultiplier` | 4 | Multiplies the attribute value after all other calculations. |
| `BaseAddition` | 5 | Adds a value to the base attribute. |
| `BaseMultiplier` | 6 | Multiplies the base attribute value. |
| `BaseFinalAddition` | 7 | Adds a value to the base attribute after all other calculations. |
| `BaseFinalMultiplier` | 8 | Multiplies the base attribute value after all other calculations. |
| `Enum` | 9 | Enumerated type modifier. |
| `None` | 99999 | No modifier. |

## Structs

### `AttributeBlackboard`
Represents an attribute entry in a blackboard system.

| Field | Type | Description |
|---|---|---|
| `key` | `string` | The key of the attribute. |
| `value` | `double` | The numerical value of the attribute. |
| `valueStr` | `string` | The string representation of the attribute value. |

### `AttributeShowConfig`
Configuration for how an attribute should be displayed.

| Field | Type | Description |
|---|---|---|
| `attributeHint` | `I18nRef` | Localized hint for the attribute. |
| `attributeHintSubs` | `I18nRef[]` | Localized sub-hints for the attribute. |
| `attributeModifier` | `ModifierType` | The type of modifier applied to the attribute. |
| `charFullAttrDisplayType` | `int` | Display type for character full attributes. |
| `defaultDisplayType` | `int` | Default display type. |
| `equipFullAttrDisplayType` | `int` | Display type for equip full attributes. |
| `index` | `int` | Index of the attribute. |
| `isReduce` | `bool` | Indicates if the attribute is a reduction. |
| `name` | `I18nRef` | Localized name of the attribute. |
| `showDiffFromDefault` | `bool` | Indicates if difference from default should be shown. |
| `showPercent` | `bool` | Indicates if the attribute should be shown as a percentage. |
| `valueFormat` | `string` | Format string for the attribute value. |

### `AttributeShowConfigList`
A wrapper for an array of `AttributeShowConfig`.

### `Attributes`
Represents metadata for an attribute.

| Field | Type | Description |
|---|---|---|
| `attributeType` | `AttributeType` | The type of the attribute. |
| `bigIconName` | `string` | Name of the big icon for the attribute. |
| `defaultValue` | `double` | Default value of the attribute. |
| `hasMaxValue` | `bool` | Indicates if the attribute has a maximum value. |
| `hasMinValue` | `bool` | Indicates if the attribute has a minimum value. |
| `iconName` | `string` | Name of the icon for the attribute. |
| `maxValue` | `double` | Maximum value of the attribute. |
| `minValue` | `double` | Minimum value of the attribute. |

### `AttributeModifier`
Represents a modifier that can be applied to an attribute.

| Field | Type | Description |
|---|---|---|
| `attrType` | `AttributeType` | The type of attribute being modified. |
| `attrValue` | `double` | The value of the modifier. |
| `modifierType` | `ModifierType` | The type of modification (e.g., addition, multiplier). |
| `modifyAttributeType` | `ModifyAttributeType` | The specific type of attribute modification. |

| Method | Description |
|---|---|
| `ConvertToAtkAttribute(AttributeType attributeType)` | Converts a base attribute type to its corresponding attack increase factor attribute type. |
| `FromAttribute(EndfieldAttribute attribute, ModifierType modifierType)` | Creates an `AttributeModifier` from an `EndfieldAttribute` and a `ModifierType`. |
| `ToString()` | Returns a string representation of the modifier. |

### `EndfieldAttribute`
Represents a simple attribute with its type and value.

| Field | Type | Description |
|---|---|---|
| `attrType` | `AttributeType` | The type of the attribute. |
| `attrValue` | `double` | The value of the attribute. |

| Method | Description |
|---|---|
| `ToModifier(ModifierType type)` | Converts the attribute to an `AttributeModifier` with a specified `ModifierType`. |

### `AttributeList`
A wrapper for an array of `EndfieldAttribute`.

## Classes

### `AttributeShowConfigTable`
A `DataTable` for `AttributeShowConfigList`, indexed by `AttributeType`.

### `AttributeMetaTable`
A `DataTable` for `Attributes`.
