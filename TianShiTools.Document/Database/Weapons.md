# Weapons.cs Documentation

This file defines data structures and tables for various weapon-related data, including basic weapon information, breakthrough templates, experience items, potential upgrade items, talent templates, and upgrade templates.

## Enums

### `WeaponType`
Specifies the type of weapon.

| Member | Value | Description |
|---|---|---|
| `Sword` | 1 | Represents a sword weapon. |
| `Wand` | 2 | Represents a wand weapon. |
| `Claymores` | 3 | Represents a claymore weapon. |
| `Lance` | 5 | Represents a lance weapon. |
| `Pistol` | 6 | Represents a pistol weapon. |

## Structs

### `WeaponBasicData`
Contains fundamental data for a weapon.

| Field | Type | Description |
|---|---|---|
| `breakthroughTemplateId` | `string` | ID of the breakthrough template. |
| `engName` | `I18nRef` | Localized English name of the weapon. |
| `levelTemplateId` | `string` | ID of the level template. |
| `maxLv` | `int` | Maximum level of the weapon. |
| `modelPath` | `string` | Path to the weapon's 3D model. |
| `potentialUpItemList` | `string[]` | List of items required for potential upgrades. |
| `rarity` | `int` | Rarity level of the weapon. |
| `talentTemplateId` | `string` | ID of the talent template. |
| `weaponDesc` | `I18nRef` | Localized description of the weapon. |
| `weaponId` | `string` | Unique identifier for the weapon. |
| `weaponPotentialSkill` | `string` | Potential skill associated with the weapon. |
| `weaponSkillList` | `string[]` | List of skills associated with the weapon. |
| `weaponType` | `WeaponType` | Type of the weapon. |

### `SkillLevelBound`
Defines the lower and upper bounds for a skill level.

| Field | Type | Description |
|---|---|---|
| `lowerBound` | `int` | The minimum skill level. |
| `upperBound` | `int` | The maximum skill level. |

### `WeaponBreakthroughTemplateDataList`
Contains a list of data for weapon breakthrough at a specific level.

| Field | Type | Description |
|---|---|---|
| `breakItemList` | `ItemStack[]` | Items required for breakthrough. |
| `breakthroughGold` | `int` | Gold cost for breakthrough. |
| `breakthroughLv` | `int` | Breakthrough level. |
| `breakthroughShowLv` | `int` | Display breakthrough level. |
| `skillLevelBounds` | `SkillLevelBound[]` | Skill level bounds after breakthrough. |

### `WeaponBreakthroughTemplateData`
Contains an array of `WeaponBreakthroughTemplateDataList`.

| Method | Description |
|---|---|
| `GetBoundsDataByWeaponLevel(int level)` | Returns breakthrough data based on weapon level. |
| `GetBoundsDataByBreakthroughLevel(int level)` | Returns breakthrough data based on breakthrough display level. |

### `WeaponExpItem`
Defines an item used for weapon experience.

| Field | Type | Description |
|---|---|---|
| `expItemId` | `string` | Unique identifier for the experience item. |
| `itemExp` | `int` | Experience provided by the item. |
| `weaponExp` | `int` | Weapon experience provided. |
| `weaponExpConvertRatio` | `double` | Conversion ratio for weapon experience. |

### `WeaponPotentialUpItem`
Defines an item used for weapon potential upgrades.

| Field | Type | Description |
|---|---|---|
| `itemId` | `string` | Unique identifier for the item. |
| `weaponIds` | `string[]` | List of weapon IDs this item can upgrade. |

### `SkillLevelExtraBound`
Defines extra lower and upper bounds for a skill level.

| Field | Type | Description |
|---|---|---|
| `lowerBound` | `int` | The minimum skill level. |
| `upperBound` | `int` | The maximum skill level. |

### `WeaponTalentTemplateDataList`
Contains a list of data for weapon talent at a specific level.

| Field | Type | Description |
|---|---|---|
| `skillLevelExtraBounds` | `SkillLevelExtraBound[]` | Extra skill level bounds. |
| `talentLv` | `int` | Talent level. |

### `WeaponTalentTemplateData`
Contains an array of `WeaponTalentTemplateDataList`.

### `WeaponUpgradeTemplateSumList`
Contains summarized data for weapon upgrades at a specific level.

| Field | Type | Description |
|---|---|---|
| `lvUpExpSum` | `int` | Cumulative experience needed for level up. |
| `lvUpGoldSum` | `int` | Cumulative gold needed for level up. |
| `weaponLv` | `int` | Weapon level. |

### `WeaponUpgradeTemplateSumData`
Contains an array of `WeaponUpgradeTemplateSumList`.

### `WeaponUpgradeTemplateTableData`
Contains detailed data for weapon upgrades at a specific level.

| Field | Type | Description |
|---|---|---|
| `baseAtk` | `int` | Base attack value. |
| `lvUpExp` | `int` | Experience needed for level up. |
| `lvUpGold` | `int` | Gold needed for level up. |
| `weaponLv` | `int` | Weapon level. |

### `WeaponUpgradeTemplateList`
Contains an array of `WeaponUpgradeTemplateTableData`.

## Classes

### `WeaponBasicTable`
A `DataTable` for `WeaponBasicData`.

### `WeaponBreakThroughTemplateTable`
A `DataTable` for `WeaponBreakthroughTemplateData`.

### `WeaponExpItemTable`
A `DataTable` for `WeaponExpItem`.

### `WeaponPotentialUpItemTable`
A `DataTable` for `WeaponPotentialUpItem`.

### `WeaponTalentTemplateTable`
A `DataTable` for `WeaponTalentTemplateData`.

### `WeaponUpgradeTemplateSumTable`
A `DataTable` for `WeaponUpgradeTemplateSumData`.

### `WeaponUpgradeTemplateTable`
A `DataTable` for `WeaponUpgradeTemplateList`.
