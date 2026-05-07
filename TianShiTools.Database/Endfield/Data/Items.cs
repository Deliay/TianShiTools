namespace TianShiTools.Database.Endfield.Data;

public enum ItemType
{
    AchievementItem = 100,
    CharPotentialUp = 42,
    GemLockedTermBox = 60,
    Blueprint = 12,
    FormulaLevelUp = 40,
    Equip = 6,
    MissionItem = 13,
    BPTicketLTItem = 85,
    WeekRaidBagItem = 72,
    UnlockCharPicture = 76,
    EquipFormula = 47,
    Material = 8,
    FormulaUnlock = 39,
    GachaByproducts = 49,
    WeaponGem = 19,
    TacticalItem = 48,
    WeekRaidTech = 75,
    SysBluePrint = 64,
    Weapon = 5,
    FacTechPoint = 92,
    ForgottenPuzzle = 32,
    DomainExp = 65,
    NormalBuilding = 9,
    SpecialBuilding = 10,
    ConsumableItem = 52,
    EtherSubmitBuffItem = 91,
    UserAvatar = 66,
    PRTS = 99,
    TicketGachaLTReward = 81,
    Logistics = 11,
    BusinessCardTopic = 68,
    Seed = 34,
    APLimitReward = 62,
    WeekRaidDepositItem = 73,
    SpaceshipExhibition = 69,
    Originium = 29,
    DomainRandGoods = 56,
    WpnExpItem = 25,
    FuncBuilding = 54,
    ItemCase = 43,
    Char = 4,
    Gift = 33,
    TicketGachaLTItem = 82,
    WeekRaidMine = 71,
    PhotoFilter = 58,
    CardExp = 7,
    DashEnergyLimit = 50,
    AdventureExp = 37,
    APGameplay = 21,
    APFeedIn = 97,
    APLimitItem = 63,
    APItem = 22,
    GemEnergyPointItem = 78,
    spMaterial = 95,
    BPDoubleReward = 98,
    TicketGacha = 14,
    SettlementBandwidth = 80,
    PhotoSticker = 70,
    WeaponGold = 79,
    UserAvatarFrame = 67,
    DomainGold = 53,
    BPExp = 84,
    CharGradeUp = 27,
    spCrown = 96,
    DailyActivation = 38,
    Diamond = 2,
    MinePoint = 28,
    EnemyCoin = 45,
    LiquidPoint = 41,
    EquipEnhanceItem = 88,
    MapDetector = 55,
    WpnBreakMat = 26,
    MonthlycardItemReward = 90,
    WeaponPotentialUp = 87,
    MonthlycardItem = 89,
    GachaRecruitmentLetter = 83,
    Gold = 1,
    ItemMusic = 59,
    SettlementExp = 51,
    SpaceshipGold = 44,
    SpaceshipInfoTokens = 57,
    WeekRaidBPScore = 77,
    WeekRaidGold = 74,
    GemEnhancement = 61,
    BPTicketLTReward = 86
}

public enum ItemShowingType
{
    None = 0,
    Usable = 5,
    EquipRing = 10,
    EquipHead = 8,
    Ore = 1,
    Product = 4,
    Producer = 17,
    Doodad = 15,
    Nurturance = 16,
    EquipBody = 9,
    Plant = 2
}

public enum ItemValuableTabType
{
    Factory = 6,
    CommercialItem = 10,
    Equip = 3,
    MissionItem = 5,
    WeaponGem = 2,
    HiddenItem = 7,
    Weapon = 1,
    SpecialItem = 4
}

public readonly record struct ItemTypeData(
    bool barkWhenGot,
    int bgType,
    bool hideItemInBagToast,
    bool hideNewToast,
    ItemType itemType,
    I18nRef name,
    bool showCount,
    bool showCountInTips,
    int storageSpace,
    int unlockSystemType,
    int valuableTabType
);

public class ItemTypeTable : DataTable<ItemTypeTable, ItemTypeData>
{
    public ItemTypeData this[ItemType index] => base[(int)index];
}

public readonly record struct ItemShowingTypeData(
    string icon,
    I18nRef name,
    int sortId,
    ItemShowingType type
);

public class ItemShowingTypeTable : DataTable<ItemShowingTypeTable, ItemShowingTypeData> { }

public readonly record struct ValuableDepotData(
    int gridLimit,
    string icon,
    bool isHidden,
    I18nRef name,
    int sortId,
    int[] storageItemType,
    ItemValuableTabType type
);

public class ValuableDepot : DataTable<ValuableDepot, ValuableDepotData> { }

public readonly record struct ItemData(
    bool backpackCanDiscard,
    I18nRef decoDesc,
    I18nRef desc,
    string iconCompositeId,
    string iconId,
    string id,
    int maxBackpackStackCount,
    int maxStackCount,
    string modelKey,
    I18nRef name,
    string[] noObtainWayConditionId,
    I18nRef noObtainWayHint,
    string[] noObtainWayId,
    bool notObtainShow,
    string notObtainShowTimeId,
    string[] obtainWayIds,
    string[] outcomeItemIds,
    int rarity,
    bool showAllDepotCount,
    ItemShowingType showingType,
    int sortId1,
    int sortId2,
    ItemType type,
    bool valuableDepotRedDot,
    ItemValuableTabType valuableTabType
);

public class ItemTable : DataTable<ItemTable, ItemData> {}


public readonly record struct BuffBBData(
    AttributeBlackboard[] blackboard,
    string buffId
);

public readonly record struct SkillBBData(
    AttributeBlackboard[] blackboard,
    string skillId,
    string skillPath
);

public readonly record struct UseAction(
    BuffBBData buffBBData,
    SkillBBData skillBBData,
    int useType
);

public readonly record struct UseItemData(
    double duration,
    int effectType,
    bool isPersistentBuff,
    bool isValuableDepot,
    string itemId,
    I18nRef itemUseDesc,
    string stackingKey,
    int targetNumType,
    int uiType,
    UseAction[] useActions
);

public class UseItemTable : DataTable<UseItemTable, UseItemData> {}

public readonly record struct ItemStack(string id, int count)
{
    public static ItemStack Gold(int amount) => new ItemStack("item_gold", amount);


    public static IEnumerable<ItemStack> GetOperatorExpItemsLessLv60(int totalExp)
    {
        var highCards = totalExp / 10000;
        var remaining = totalExp % 10000;
        var midCards = remaining / 1000;
        remaining %= 1000;
        var lowCards = (remaining + 199) / 200; // Round up

        if (highCards > 0) yield return new ItemStack("item_expcard_stage1_high", highCards);
        if (midCards > 0) yield return new ItemStack("item_expcard_stage1_mid", midCards);
        if (lowCards > 0) yield return new ItemStack("item_expcard_stage1_low", lowCards);
    }

    public static IEnumerable<ItemStack> GetWeaponExpItems(int totalExp)
    {
        var highCards = totalExp / 10000;
        var remaining = totalExp % 10000;
        var midCards = remaining / 1000;
        remaining %= 1000;
        var lowCards = (remaining + 99) / 100; // Round up
        if (highCards > 0) yield return new ItemStack("item_weapon_expcard_high", highCards);
        if (midCards > 0) yield return new ItemStack("item_weapon_expcard_mid", midCards);
        if (lowCards > 0) yield return new ItemStack("item_weapon_expcard_low", lowCards);
    }

    public static IEnumerable<ItemStack> GetOperatorExpItemsGreaterLv60(int totalExp)
    {
        var highCards = totalExp / 10000;
        var remaining = totalExp % 10000;
        var lowCards = (remaining + 999) / 1000;
        if (highCards > 0) yield return new ItemStack("item_expcard_stage2_high", highCards);
        if (lowCards > 0) yield return new ItemStack("item_expcard_stage2_low", lowCards);
    }
}

public readonly record struct UsableItemChestTableData(
    string id,
    List<int> randomChestItemCounts,
    List<string> randomChestItemIds,
    List<string> rewardIdList,
    int selectedCount,
    int type
);

public class UsableItemChestTable : DataTable<UsableItemChestTable, UsableItemChestTableData> {}

public readonly record struct RewardTableData(
    ItemStack[] itemBundles,
    ItemStack[] probItemBundles,
    string rewardId
);

public class RewardTable : DataTable<RewardTable, RewardTableData> {}