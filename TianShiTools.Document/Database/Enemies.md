# Enemies.cs Documentation

This file contains data structures and tables related to enemy entities in the game, including their attributes, display information, and abilities.

## Structs

### `EnemyData`
Represents the core data for an enemy.

| Field | Type | Description |
|---|---|---|
| `aiTemplateId` | `string` | ID of the AI template used by the enemy. |
| `attrModifiers` | `AttributeModifier[]` | Array of attribute modifiers applied to the enemy. |
| `attrTemplateId` | `string` | ID of the attribute template used by the enemy. |
| `autoLockCancelTime` | `double` | Time after which auto-lock is cancelled. |
| `autoLockCancelType` | `int` | Type of auto-lock cancellation. |
| `bornBuffs` | `string[]` | Array of buffs the enemy is born with. |
| `enemyId` | `string` | Unique identifier for the enemy. |
| `isDangerous` | `bool` | Indicates if the enemy is considered dangerous. |
| `modelId` | `string` | ID of the enemy's model. |
| `serverDeathCheck` | `bool` | Indicates if server performs death check. |
| `showBigEffect` | `bool` | Indicates if big effects should be shown for this enemy. |
| `showBigHeadbar` | `bool` | Indicates if a big headbar should be shown for this enemy. |
| `templateId` | `string` | Template ID for the enemy. |

### `EnemyTemplateDisplayInfo`
Provides display information for an enemy template.

| Field | Type | Description |
|---|---|---|
| `abilityDescIds` | `string[]` | IDs of ability descriptions. |
| `description` | `I18nRef` | Localized description of the enemy template. |
| `displayType` | `int` | Display type of the enemy template. |
| `distributionIds` | `string[]` | IDs for distribution. |
| `name` | `I18nRef` | Localized name of the enemy template. |
| `nickname` | `I18nRef` | Localized nickname of the enemy template. |
| `tags` | `string[]` | Tags associated with the enemy template. |
| `templateId` | `string` | Template ID. |

### `EnemyTemplate`
Represents an enemy template.

| Field | Type | Description |
|---|---|---|
| `templateId` | `string` | Template ID. |

### `EnemyAbilityDesc`
Describes an enemy's ability.

| Field | Type | Description |
|---|---|---|
| `abilityId` | `string` | Unique identifier for the ability. |
| `description` | `I18nRef` | Localized description of the ability. |
| `name` | `I18nRef` | Localized name of the ability. |

### `EnemyDisplayInfo`
Provides display information for a specific enemy.

| Field | Type | Description |
|---|---|---|
| `abilityDescIds` | `string` | IDs of ability descriptions. |
| `description` | `I18nRef` | Localized description of the enemy. |
| `enemyId` | `string` | Unique identifier for the enemy. |
| `name` | `I18nRef` | Localized name of the enemy. |
| `nickname` | `I18nRef` | Localized nickname of the enemy. |
| `templateId` | `string` | Template ID. |

### `EnemyAttributeTemplateData`
Defines attribute template data for enemies.

| Field | Type | Description |
|---|---|---|
| `aoiRadius` | `double` | Area of interest radius. |
| `attackValueAgainstTower` | `double` | Attack value against towers. |
| `breakingAttackedAtbObtain` | `double` | Attribute obtain value when breaking attacked. |
| `crystDmgResistScalar` | `double` | Crystal damage resistance scalar. |
| `fireDmgResistScalar` | `double` | Fire damage resistance scalar. |
| `initialSuperArmor` | `int` | Initial super armor value. |
| `levelDependentAttributes` | `AttributeList[]` | Attributes that depend on level. |
| `levelIndependentAttributes` | `AttributeList` | Attributes that are independent of level. |
| `maxResilience` | `double` | Maximum resilience. |
| `naturalDmgResistScalar` | `double` | Natural damage resistance scalar. |
| `physicalDmgResistScalar` | `double` | Physical damage resistance scalar. |
| `poiseKnotBuffList` | `string[]` | List of poise knot buffs. |
| `poiseKnotPctList` | `double[]` | List of poise knot percentages. |
| `pulseDmgResistScalar` | `double` | Pulse damage resistance scalar. |
| `pushedBackCoefficient` | `double` | Coefficient for being pushed back. |
| `resilienceDecreaseWhenHurt` | `double` | Resilience decrease when hurt. |
| `resilienceFullRecoverTime` | `double` | Time for full resilience recovery. |
| `resilienceRecover` | `double` | Resilience recovery amount. |
| `resilienceRecoverInterval` | `double` | Resilience recovery interval. |
| `superArmorWhenResilienceZero` | `int` | Super armor value when resilience is zero. |
| `templateId` | `string` | Template ID. |
| `zeroPoiseSuperArmor` | `int` | Super armor value when poise is zero. |

### `EnemyDamageTakenLevel`
Defines damage taken levels for enemies.

| Field | Type | Description |
|---|---|---|
| `damageTakenLevel` | `int` | Damage taken level. |
| `damageTakenScalar` | `double` | Scalar for damage taken. |
| `name` | `I18nRef` | Localized name of the damage taken level. |

## Classes

### `EnemyTable`
A `DataTable` for `EnemyData`.

### `EnemyTemplateDisplayInfoTable`
A `DataTable` for `EnemyTemplateDisplayInfo`.

### `EnemyTemplateTable`
A `DataTable` for `EnemyTemplate`.

### `EnemyAbilityDescTable`
A `DataTable` for `EnemyAbilityDesc`.

### `EnemyDisplayInfoTable`
A `DataTable` for `EnemyDisplayInfo`.

### `EnemyDamageTakenLevelTable`
A `DataTable` for `EnemyDamageTakenLevel`.
