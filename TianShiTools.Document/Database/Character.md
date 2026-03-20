# Character.cs Documentation

This file defines data structures and tables related to characters in the game, including their attributes, CV information, professions, growth, skills, and talents.

## Enums

### `ProfessionType`
Defines the different profession types for characters.

| Member | Value | Description |
|---|---|---|
| `GUARD` | 0 | Guard profession. |
| `DEFENDER` | 2 | Defender profession. |
| `SUPPORTER` | 4 | Supporter profession. |
| `CASTER` | 5 | Caster profession. |
| `VANGUARD` | 7 | Vanguard profession. |
| `ASSAULT` | 8 | Assault profession. |

### `CharacterProfileUnlockType`
Defines how character profile records and voice data can be unlocked.

| Member | Value | Description |
|---|---|---|
| `DefaultUnlock` | 0 | Unlocked by default. |
| `ReachBreakStage` | 2 | Unlocked by reaching a certain break stage. |
| `ReachFavorability` | 4 | Unlocked by reaching a certain favorability level. |

### `TalentNodeType`
Defines the types of nodes in a character's talent tree.

| Member | Value | Description |
|---|---|---|
| `None` | 0 | No specific talent node type. |
| `CharBreak` | 1 | Character breakthrough node. |
| `EquipBreak` | 2 | Equip breakthrough node. |
| `Attr` | 3 | Attribute node. |
| `PassiveSkill` | 4 | Passive skill node. |
| `FactorySkill` | 5 | Factory skill node. |

### `SkillTargetParamType`
Defines the types of parameters that can be modified for a skill.

| Member | Value | Description |
|---|---|---|
| `None` | 0 | No specific parameter type. |
| `CostValue` | 1 | Cost value of the skill. |
| `CoolDown` | 2 | Cooldown of the skill. |

### `SkillModifierType`
Defines how a skill parameter can be modified.

| Member | Value | Description |
|---|---|---|
| `None` | 0 | No modification. |
| `Add` | 1 | Add a value. |
| `Multiply` | 2 | Multiply by a value. |
| `Overwrite` | 3 | Overwrite with a new value. |

### `TalentModifierType`
Defines the types of modifications a talent can apply.

| Member | Value | Description |
|---|---|---|
| `None` | 0 | No modification. |
| `AddPassiveSkill` | 1 | Adds a passive skill. |
| `ChangeSkillParam` | 2 | Changes a skill parameter. |
| `ChangeSkillBlackboard` | 3 | Changes a skill blackboard entry. |
| `ModifyAttr` | 4 | Modifies an attribute. |
| `AddBuff` | 5 | Adds a buff. |

## Structs

### `CharacterAttributeList`
Represents a list of attributes for a character at a specific break stage.

| Field | Type | Description |
|---|---|---|
| `Attribute` | `AttributeList` | The list of attributes. |
| `breakStage` | `int` | The break stage associated with these attributes. |

| Indexer | Description |
|---|---|
| `this[AttributeType index]` | Returns the `attrValue` for the specified `AttributeType`. |

| Method | Description |
|---|---|
| `AsEnumerable()` | Returns an enumerable collection of `EndfieldAttribute`. |

### `CharacterCv`
Contains voice actor (CV) names for a character in different languages.

| Field | Type | Description |
|---|---|---|
| `ChiCVName` | `I18nRef` | Localized Chinese CV name. |
| `EngCVName` | `I18nRef` | Localized English CV name. |
| `JapCVName` | `I18nRef` | Localized Japanese CV name. |
| `KorCVName` | `I18nRef` | Localized Korean CV name. |
| `charId` | `string` | Unique identifier for the character. |

### `Character`
Represents core character data.

| Field | Type | Description |
|---|---|---|
| `attributes` | `CharacterAttributeList[]` | Array of attribute lists for different break stages. |
| `charBattleTagIds` | `string[]` | Battle tag IDs for the character. |
| `charId` | `string` | Unique identifier for the character. |
| `charTypeId` | `string` | Type ID of the character. |
| `cvName` | `CharacterCv` | Voice actor names. |
| `dontInterruptCombo` | `bool` | Indicates if combos should not be interrupted. |
| `engName` | `string` | English name of the character. |
| `mainAttrType` | `AttributeType` | Main attribute type of the character. |
| `name` | `I18nRef` | Localized name of the character. |
| `profession` | `ProfessionType` | Profession of the character. |
| `department` | `string` | Department of the character. |
| `profileRecord` | `ProfileRecordData[]` | Array of profile record data. |
| `profileVoice` | `ProfileVoiceData[]` | Array of profile voice data. |
| `rarity` | `int` | Rarity of the character. |
| `resilienceDeductionFactor` | `double` | Factor for resilience deduction. |
| `sortOrder` | `int` | Sort order for the character. |
| `subAttrType` | `AttributeType` | Sub attribute type of the character. |
| `superArmor` | `int` | Super armor value. |
| `weaponType` | `WeaponType` | Preferred weapon type of the character. |

| Method | Description |
|---|---|
| `FindAttribute(AttributeType type, double value)` | Finds a `CharacterAttributeList` based on an attribute type and value. |

### `ProfileRecordData`
Represents a character's profile record entry.

| Field | Type | Description |
|---|---|---|
| `charId` | `string` | Unique identifier for the character. |
| `id` | `string` | Unique identifier for the record. |
| `recordDesc` | `I18nRef` | Localized description of the record. |
| `recordID` | `string` | ID of the record. |
| `recordIndex` | `int` | Index of the record. |
| `recordTitle` | `I18nRef` | Localized title of the record. |
| `unlockType` | `CharacterProfileUnlockType` | Type of unlock condition. |
| `unlockValue` | `int` | Value required to unlock. |

### `ProfileVoiceData`
Represents a character's profile voice entry.

| Field | Type | Description |
|---|---|---|
| `charId` | `string` | Unique identifier for the character. |
| `id` | `string` | Unique identifier for the voice data. |
| `unlockType` | `CharacterProfileUnlockType` | Type of unlock condition. |
| `unlockValue` | `int` | Value required to unlock. |
| `voId` | `string` | Voice-over ID. |
| `voiceDesc` | `I18nRef` | Localized description of the voice. |
| `voiceIndex` | `int` | Index of the voice. |
| `voiceTitle` | `I18nRef` | Localized title of the voice. |

### `CharacterPotential`
Represents a character's potential upgrade information.

| Field | Type | Description |
|---|---|---|
| `itemCnts` | `int[]` | Item counts required for potential upgrade. |
| `itemIds` | `string[]` | Item IDs required for potential upgrade. |
| `level` | `int` | Level of the potential. |
| `name` | `I18nRef` | Localized name of the potential. |
| `potentialEffectId` | `string` | ID of the potential effect. |
| `unlockCardTopicItem` | `string` | Item to unlock card topic. |
| `unlockCharPictureItemList` | `string[]` | List of items to unlock character pictures. |

### `CharacterPotentialUnlockBundle`
Contains a bundle of `CharacterPotential`.

| Method | Description |
|---|---|
| `GetPotentialByLevel(int level)` | Returns potential data based on character level. |

### `CharacterBreakCost`
Represents the cost for a character's breakthrough.

| Field | Type | Description |
|---|---|---|
| `breakStage` | `int` | Breakthrough stage. |
| `charId` | `string` | Unique identifier for the character. |
| `description` | `I18nRef` | Localized description of the breakthrough. |
| `equipTierLimit` | `int` | Equip tier limit after breakthrough. |
| `name` | `I18nRef` | Localized name of the breakthrough. |
| `nodeId` | `string` | Node ID. |
| `nodeType` | `TalentNodeType` | Type of talent node. |
| `requiredItem` | `ItemStack[]` | Items required for breakthrough. |

### `CharacterSkillGroup`
Represents a group of character skills.

| Field | Type | Description |
|---|---|---|
| `desc` | `I18nRef` | Localized description of the skill group. |
| `icon` | `string` | Icon for the skill group. |
| `name` | `I18nRef` | Localized name of the skill group. |
| `skillGroupId` | `string` | Unique identifier for the skill group. |
| `skillGroupType` | `int` | Type of the skill group. |
| `skillIdList` | `string[]` | List of skill IDs in the group. |

### `CharacterSkillLevelUp`
Represents the cost and items required for a character skill level up.

| Field | Type | Description |
|---|---|---|
| `goldCost` | `int` | Gold cost for level up. |
| `itemBundle` | `ItemStack[]` | Items required for level up. |
| `level` | `int` | Skill level. |
| `skillGroupId` | `string` | Unique identifier for the skill group. |

### `CharacterTalentAttributeNodeInfo`
Information for a character talent attribute node.

| Field | Type | Description |
|---|---|---|
| `attributeModifier` | `AttributeModifier` | Attribute modifier applied by this node. |
| `breakStage` | `int` | Breakthrough stage required. |
| `desc` | `I18nRef` | Localized description. |
| `favorability` | `int` | Favorability required. |
| `title` | `I18nRef` | Localized title. |

### `CharacterTalentFactorySkillNode`
Information for a character talent factory skill node.

| Field | Type | Description |
|---|---|---|
| `breakStage` | `int` | Breakthrough stage required. |
| `index` | `int` | Index of the node. |
| `level` | `int` | Level of the skill. |

### `CharacterTalentPassiveSkillNode`
Information for a character talent passive skill node.

| Field | Type | Description |
|---|---|---|
| `breakStage` | `int` | Breakthrough stage required. |
| `iconId` | `string` | Icon ID for the skill. |
| `index` | `int` | Index of the node. |
| `level` | `int` | Level of the skill. |
| `name` | `I18nRef` | Localized name of the skill. |
| `talentEffectId` | `string` | ID of the talent effect. |

### `CharacterTalentNode`
Represents a node in the character's talent tree.

| Field | Type | Description |
|---|---|---|
| `attributeNodeInfo` | `CharacterTalentAttributeNodeInfo` | Information if it's an attribute node. |
| `factorySkillNodeInfo` | `CharacterTalentFactorySkillNode` | Information if it's a factory skill node. |
| `nodeId` | `string` | Unique identifier for the node. |
| `nodeType` | `TalentNodeType` | Type of the talent node. |
| `passiveSkillNodeInfo` | `CharacterTalentPassiveSkillNode` | Information if it's a passive skill node. |
| `requiredItem` | `ItemStack[]` | Items required to unlock this node. |

### `CharacterGrowth`
Represents a character's growth data, including breakthrough costs, skill groups, and talent nodes.

| Field | Type | Description |
|---|---|---|
| `charBreakCostMap` | `CharacterBreakCostMap` | Map of character breakthrough costs. |
| `charId` | `string` | Unique identifier for the character. |
| `charTypeId` | `string` | Type ID of the character. |
| `defaultWeaponId` | `string` | Default weapon ID. |
| `engName` | `string` | English name of the character. |
| `mainAttrType` | `AttributeType` | Main attribute type. |
| `name` | `I18nRef` | Localized name of the character. |
| `profession` | `ProfessionType` | Profession of the character. |
| `rarity` | `int` | Rarity of the character. |
| `skillGroupMap` | `CharacterSkillGroup` | Map of character skill groups. |
| `skillLevelUp` | `CharacterSkillLevelUp[]` | Array of skill level up data. |
| `subAttrType` | `AttributeType` | Sub attribute type. |
| `talentNodeMap` | `CharacterTalentNodeMap` | Map of character talent nodes. |
| `weaponType` | `WeaponType` | Weapon type. |

### `CharacterLevelUp`
Represents the experience and gold required for a character to level up.

| Field | Type | Description |
|---|---|---|
| `exp` | `int` | Experience required. |
| `gold` | `int` | Gold required. |

### `CharacterType`
Represents a character type with its properties.

| Field | Type | Description |
|---|---|---|
| `charTypeId` | `string` | Unique identifier for the character type. |
| `color` | `string` | Color associated with the character type. |
| `damageType` | `int` | Damage type. |
| `icon` | `string` | Icon for the character type. |
| `name` | `I18nRef` | Localized name of the character type. |

### `CharBreakNode`
Represents a character breakthrough node.

| Field | Type | Description |
|---|---|---|
| `breakStage` | `int` | Breakthrough stage. |
| `equipTierLimit` | `int` | Equip tier limit. |
| `nodeId` | `string` | Node ID. |
| `talentNodeType` | `TalentNodeType` | Type of talent node. |

### `CharBreakStageData`
Represents data for a character breakthrough stage.

| Field | Type | Description |
|---|---|---|
| `breakStage` | `int` | Breakthrough stage. |
| `comboSkillLevel` | `int` | Combo skill level. |
| `maxCharLevel` | `int` | Maximum character level. |
| `minCharLevel` | `int` | Minimum character level. |
| `normalAttackSkillLevel` | `int` | Normal attack skill level. |
| `normalSkillLevel` | `int` | Normal skill level. |
| `ultimateSkillLevel` | `int` | Ultimate skill level. |

### `CharBreakData`
Represents character breakthrough data.

| Field | Type | Description |
|---|---|---|
| `availableExpItems` | `List<string>` | List of available experience items. |
| `breakStatus` | `int` | Breakthrough status. |
| `expType` | `int` | Experience type. |
| `goldCost` | `int` | Gold cost. |
| `maxLevel` | `int` | Maximum level. |

### `SkillBbModifier`
Represents a skill blackboard modifier.

| Field | Type | Description |
|---|---|---|
| `bbKey` | `string` | Blackboard key. |
| `floatValue` | `double` | Float value. |
| `modifyType` | `SkillModifierType` | Modification type. |
| `skillId` | `string` | Skill ID. |
| `stringValue` | `string` | String value. |

### `SkillParamModifier`
Represents a skill parameter modifier.

| Field | Type | Description |
|---|---|---|
| `modifyType` | `SkillModifierType` | Modification type. |
| `paramType` | `SkillTargetParamType` | Parameter type. |
| `paramValue` | `double` | Parameter value. |
| `skillId` | `string` | Skill ID. |

### `DataList`
Represents a list of data for potential talent effects.

| Field | Type | Description |
|---|---|---|
| `attachBuff` | `BuffBBData` | Attached buff blackboard data. |
| `attachSkill` | `SkillBBData` | Attached skill blackboard data. |
| `attrModifier` | `AttributeModifier` | Attribute modifier. |
| `modifyType` | `TalentModifierType` | Modification type. |
| `skillBbModifier` | `SkillBbModifier` | Skill blackboard modifier. |
| `skillParamModifier` | `SkillParamModifier` | Skill parameter modifier. |

### `PotentialTalentEffectData`
Represents data for a potential talent effect.

| Field | Type | Description |
|---|---|---|
| `dataList` | `List<DataList>` | List of data. |
| `desc` | `I18nRef` | Localized description. |
| `id` | `string` | Unique identifier. |

| Method | Description |
|---|---|
| `Sum(Func<DataList, bool> predicate, Func<DataList, double> selector)` | Sums values from `dataList` based on a predicate and selector. |
| `SumAttribute(AttributeType type)` | Sums attribute values of a specific type. |

## Classes

### `CharacterTable`
A `DataTable` for `Character`.

### `CharacterPotentialTable`
A `DataTable` for `CharacterPotentialUnlockBundle`, indexed by `Character`.

### `CharacterBreakCostMap`
A `Dictionary` mapping `string` to `CharacterBreakCost`.

### `CharacterTalentNodeMap`
A `Dictionary` mapping `string` to `CharacterTalentNode`.

### `CharGrowthTable`
A `DataTable` for `CharacterGrowth`, indexed by `Character`.

### `CharacterLevelUpTable`
A `DataTable` for `CharacterLevelUp`.

### `CharacterTypeTable`
A `DataTable` for `CharacterType`.

### `CharBreakNodeTable`
A `DataTable` for `CharBreakNode`.

### `CharBreakStageTable`
A `DataTable` for `CharBreakStageData`.

### `CharBreakTable`
A `DataTable` for `CharBreakData`.

### `PotentialTalentEffectTable`
A `DataTable` for `PotentialTalentEffectData`, indexed by `CharacterPotential`.
