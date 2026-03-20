# Items.cs Documentation

This file defines various enumerations, structs, and classes related to items in the game, including their types, display properties, usage actions, and reward structures.

## Enums

### `ItemType`
Defines a comprehensive list of item types.

| Member | Value | Description |
|---|---|---|
| `AchievementItem` | 100 | Item related to achievements. |
| `CharPotentialUp` | 42 | Item for character potential upgrade. |
| `GemLockedTermBox` | 60 | Gem locked term box. |
| `Blueprint` | 12 | Blueprint item. |
| `FormulaLevelUp` | 40 | Formula for level up. |
| `Equip` | 6 | Equipment item. |
| `MissionItem` | 13 | Mission item. |
| `BPTicketLTItem` | 85 | Battle Pass Ticket (Limited Time) item. |
| `WeekRaidBagItem` | 72 | Weekly Raid Bag item. |
| `UnlockCharPicture` | 76 | Item to unlock character pictures. |
| `EquipFormula` | 47 | Equipment formula. |
| `Material` | 8 | Material item. |
| `FormulaUnlock` | 39 | Formula for unlocking. |
| `GachaByproducts` | 49 | Gacha byproducts. |
| `WeaponGem` | 19 | Weapon gem. |
| `TacticalItem` | 48 | Tactical item. |
| `WeekRaidTech` | 75 | Weekly Raid Tech item. |
| `SysBluePrint` | 64 | System blueprint. |
| `Weapon` | 5 | Weapon item. |
| `FacTechPoint` | 92 | Factory Tech Point. |
| `ForgottenPuzzle` | 32 | Forgotten Puzzle item. |
| `DomainExp` | 65 | Domain experience. |
| `NormalBuilding` | 9 | Normal building item. |
| `SpecialBuilding` | 10 | Special building item. |
| `ConsumableItem` | 52 | Consumable item. |
| `EtherSubmitBuffItem` | 91 | Ether Submit Buff item. |
| `UserAvatar` | 66 | User avatar. |
| `PRTS` | 99 | PRTS item. |
| `TicketGachaLTReward` | 81 | Ticket Gacha (Limited Time) Reward. |
| `Logistics` | 11 | Logistics item. |
| `BusinessCardTopic` | 68 | Business Card Topic. |
| `Seed` | 34 | Seed item. |
| `APLimitReward` | 62 | AP Limit Reward. |
| `WeekRaidDepositItem` | 73 | Weekly Raid Deposit item. |
| `SpaceshipExhibition` | 69 | Spaceship Exhibition item. |
| `Originium` | 29 | Originium. |
| `DomainRandGoods` | 56 | Domain Random Goods. |
| `WpnExpItem` | 25 | Weapon Experience item. |
| `FuncBuilding` | 43 | Functional Building. |
| `ItemCase` | 44 | Item Case. |
| `Char` | 4 | Character item. |
| `Gift` | 33 | Gift item. |
| `TicketGachaLTItem` | 82 | Ticket Gacha (Limited Time) item. |
| `WeekRaidMine` | 71 | Weekly Raid Mine item. |
| `PhotoFilter` | 58 | Photo Filter. |
| `CardExp` | 7 | Card Experience. |
| `DashEnergyLimit` | 50 | Dash Energy Limit. |
| `AdventureExp` | 37 | Adventure Experience. |
| `APGameplay` | 21 | AP Gameplay. |
| `APFeedIn` | 97 | AP Feed In. |
| `APLimitItem` | 63 | AP Limit Item. |
| `APItem` | 22 | AP Item. |
| `GemEnergyPointItem` | 78 | Gem Energy Point item. |
| `spMaterial` | 95 | Special Material. |
| `BPDoubleReward` | 98 | Battle Pass Double Reward. |
| `TicketGacha` | 14 | Ticket Gacha. |
| `SettlementBandwidth` | 80 | Settlement Bandwidth. |
| `PhotoSticker` | 70 | Photo Sticker. |
| `WeaponGold` | 79 | Weapon Gold. |
| `UserAvatarFrame` | 67 | User Avatar Frame. |
| `DomainGold` | 53 | Domain Gold. |
| `BPExp` | 84 | Battle Pass Experience. |
| `CharGradeUp` | 27 | Character Grade Up. |
| `spCrown` | 96 | Special Crown. |
| `DailyActivation` | 38 | Daily Activation. |
| `Diamond` | 2 | Diamond currency. |
| `MinePoint` | 28 | Mine Point. |
| `EnemyCoin` | 45 | Enemy Coin. |
| `LiquidPoint` | 41 | Liquid Point. |
| `EquipEnhanceItem` | 88 | Equipment Enhance Item. |
| `MapDetector` | 55 | Map Detector. |
| `WpnBreakMat` | 26 | Weapon Breakthrough Material. |
| `MonthlycardItemReward` | 90 | Monthly Card Item Reward. |
| `WeaponPotentialUp` | 87 | Weapon Potential Up. |
| `MonthlycardItem` | 89 | Monthly Card Item. |
| `GachaRecruitmentLetter` | 83 | Gacha Recruitment Letter. |
| `Gold` | 1 | Gold currency. |
| `ItemMusic` | 59 | Music item. |
| `SettlementExp` | 51 | Settlement Experience. |
| `SpaceshipGold` | 44 | Spaceship Gold. |
| `SpaceshipInfoTokens` | 57 | Spaceship Info Tokens. |
| `WeekRaidBPScore` | 77 | Weekly Raid Battle Pass Score. |
| `WeekRaidGold` | 74 | Weekly Raid Gold. |
| `GemEnhancement` | 61 | Gem Enhancement. |
| `BPTicketLTReward` | 86 | Battle Pass Ticket (Limited Time) Reward. |

### `ItemShowingType`
Defines how an item is displayed or categorized visually.

| Member | Value | Description |
|---|---|---|
| `None` | 0 | No specific showing type. |
| `Usable` | 5 | Usable item. |
| `EquipRing` | 10 | Ring equipment. |
| `EquipHead` | 8 | Head equipment. |
| `Ore` | 1 | Ore item. |
| `Product` | 4 | Product item. |
| `Producer` | 17 | Producer item. |
| `Doodad` | 15 | Doodad item. |
| `Nurturance` | 16 | Nurturance item. |
| `EquipBody` | 9 | Body equipment. |
| `Plant` | 2 | Plant item. |

### `ItemValuableTabType`
Defines categories for valuable items, often used for UI filtering.

| Member | Value | Description |
|---|---|---|
| `Factory` | 6 | Factory related items. |
| `CommercialItem` | 10 | Commercial items. |
| `Equip` | 3 | Equipment items. |
| `MissionItem` | 5 | Mission items. |
| `WeaponGem` | 2 | Weapon gems. |
| `HiddenItem` | 7 | Hidden items. |
| `Weapon` | 1 | Weapon items. |
| `SpecialItem` | 4 | Special items. |

## Structs

### `ItemTypeData`
Contains data related to an item's type and how it behaves in the UI.

| Field | Type | Description |
|---|---|---|
| `barkWhenGot` | `bool` | Indicates if a bark message is shown when the item is obtained. |
| `bgType` | `int` | Background type for the item. |
| `hideItemInBagToast` | `bool` | Indicates if the item toast in bag should be hidden. |
| `hideNewToast` | `bool` | Indicates if the new item toast should be hidden. |
| `itemType` | `ItemType` | The type of the item. |
| `name` | `I18nRef` | Localized name of the item type. |
| `showCount` | `bool` | Indicates if the item count should be shown. |
| `showCountInTips` | `bool` | Indicates if the item count should be shown in tips. |
| `storageSpace` | `int` | Storage space occupied by the item. |
| `unlockSystemType` | `int` | Type of system that unlocks this item. |
| `valuableTabType` | `int` | Valuable tab type for the item. |

### `ItemData`
Contains comprehensive data for a specific item.

| Field | Type | Description |
|---|---|---|
| `backpackCanDiscard` | `bool` | Indicates if the item can be discarded from the backpack. |
| `decoDesc` | `I18nRef` | Localized decorative description. |
| `desc` | `I18nRef` | Localized description of the item. |
| `iconCompositeId` | `string` | Composite icon ID. |
| `iconId` | `string` | Icon ID for the item. |
| `id` | `string` | Unique identifier for the item. |
| `maxBackpackStackCount` | `int` | Maximum stack count in backpack. |
| `maxStackCount` | `int` | Maximum stack count. |
| `modelKey` | `string` | Key for the item's model. |
| `name` | `I18nRef` | Localized name of the item. |
| `noObtainWayConditionId` | `string[]` | Condition IDs for no obtain way. |
| `noObtainWayHint` | `I18nRef` | Localized hint for no obtain way. |
| `noObtainWayId` | `string[]` | IDs for no obtain way. |
| `notObtainShow` | `bool` | Indicates if not obtain should be shown. |
| `notObtainShowTimeId` | `string` | ID for not obtain show time. |
| `obtainWayIds` | `string[]` | IDs for obtaining the item. |
| `outcomeItemIds` | `string[]` | IDs of outcome items. |
| `rarity` | `int` | Rarity of the item. |
| `showAllDepotCount` | `bool` | Indicates if all depot count should be shown. |
| `showingType` | `ItemShowingType` | How the item is displayed. |
| `sortId1` | `int` | Primary sort ID. |
| `sortId2` | `int` | Secondary sort ID. |
| `type` | `ItemType` | The type of the item. |
| `valuableDepotRedDot` | `bool` | Indicates if valuable depot red dot should be shown. |
| `valuableTabType` | `ItemValuableTabType` | Valuable tab type for the item. |

### `BuffBBData`
Represents buff-related blackboard data.

| Field | Type | Description |
|---|---|---|
| `blackboard` | `AttributeBlackboard[]` | Array of attribute blackboards. |
| `buffId` | `string` | Unique identifier for the buff. |

### `SkillBBData`
Represents skill-related blackboard data.

| Field | Type | Description |
|---|---|---|
| `blackboard` | `AttributeBlackboard[]` | Array of attribute blackboards. |
| `skillId` | `string` | Unique identifier for the skill. |
| `skillPath` | `string` | Path to the skill. |

### `UseAction`
Represents an action performed when an item is used.

| Field | Type | Description |
|---|---|---|
| `buffBBData` | `BuffBBData` | Buff blackboard data associated with the action. |
| `skillBBData` | `SkillBBData` | Skill blackboard data associated with the action. |
| `useType` | `int` | Type of use action. |

### `UseItemData`
Contains data related to how an item is used.

| Field | Type | Description |
|---|---|---|
| `duration` | `double` | Duration of the effect. |
| `effectType` | `int` | Type of effect. |
| `isPersistentBuff` | `bool` | Indicates if the buff is persistent. |
| `isValuableDepot` | `bool` | Indicates if it's a valuable depot item. |
| `itemId` | `string` | Unique identifier for the item. |
| `itemUseDesc` | `I18nRef` | Localized description of item use. |
| `stackingKey` | `string` | Key for stacking. |
| `targetNumType` | `int` | Target number type. |
| `uiType` | `int` | UI type. |
| `useActions` | `UseAction[]` | Array of use actions. |

### `ItemStack`
Represents a stack of items with an ID and count.

| Field | Type | Description |
|---|---|---|
| `id` | `string` | Unique identifier for the item. |
| `count` | `int` | Number of items in the stack. |

### `UsableItemChestTableData`
Contains data for usable item chests.

| Field | Type | Description |
|---|---|---|
| `id` | `string` | Unique identifier for the chest. |
| `randomChestItemCounts` | `List<int>` | List of random item counts in the chest. |
| `randomChestItemIds` | `List<string>` | List of random item IDs in the chest. |
| `rewardIdList` | `List<string>` | List of reward IDs. |
| `selectedCount` | `int` | Number of items selected. |
| `type` | `int` | Type of chest. |

### `RewardTableData`
Contains data for rewards.

| Field | Type | Description |
|---|---|---|
| `itemBundles` | `ItemStack[]` | Array of item stacks in the reward. |
| `probItemBundles` | `ItemStack[]` | Array of probabilistic item stacks in the reward. |
| `rewardId` | `string` | Unique identifier for the reward. |

## Classes

### `ItemTypeTable`
A `DataTable` for `ItemTypeData`, indexed by `ItemType`.

### `ItemTable`
A `DataTable` for `ItemData`.

### `UseItemTable`
A `DataTable` for `UseItemData`.

### `UsableItemChestTable`
A `DataTable` for `UsableItemChestTableData`.

### `RewardTable`
A `DataTable` for `RewardTableData`.
