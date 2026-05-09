using BlazorWorker.WorkerCore;
using Microsoft.JSInterop;
using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Worker;

public class BackgroundLoader(IJSRuntime js, 
    IWorkerMessageService messageService,
    NetworkDataTable<TextTable, I18nRef> Texts,
    NetworkDataTable<CharacterTable, Character> Characters,
    NetworkDataTable<CharacterTagTable, CharacterTag> CharTags,
    NetworkDataTable<CharGrowthTable, CharacterGrowth> Growths,
    NetworkDataTable<CharWpnRecommendTable, CharWpnRecommend> WpnRecommendations,
    NetworkDataTable<RewardTable, RewardTableData> RewardTable,
    NetworkDataTable<ItemTable, ItemData> ItemTable,
    NetworkDataTable<WeaponBasicTable, WeaponBasicData> WeaponTable,
    NetworkDataTable<EnemyTable, EnemyData> EnemyTable,
    NetworkDataTable<CharBattleTagTable, I18nRef> BattleTagsTable,
    NetworkDataTable<SystemJumpTable, SystemJumpTableData> JumpTable,
    NetworkDataTable<CharProfessionTable, CharProfession> ProfessionTable,
    NetworkDataTable<RichTextStyleTable, RichTextStyle> RichStyleTable,
    NetworkDataTable<BattlePassTaskTable, BattlePassTaskTableData> BpTaskTable,
    NetworkDataTable<CharLevelUpTable, CharacterLevelUp> CharLevelUpTable,
    NetworkDataTable<DisplayEnemyTypeTable, DisplayEnemyTypeData> EnemyTypeTable,
    NetworkDataTable<EnemyAbilityDescTable, EnemyAbilityDesc> AbilityDescTable,
    NetworkDataTable<EnemyTemplateDisplayInfoTable, EnemyTemplateDisplayInfo> EnemyDisplayInfoTable,
    NetworkDataTable<EnemyAttributeTemplateTable, EnemyAttributeTemplateData> EnemyAttrTemplateTable,
    NetworkDataTable<HyperlinkTextTable, HyperlinkText> HyperlinkTextTable,
    NetworkDataTable<SkillPatchTable, SkillData> SkillPatchTable,
    NetworkDataTable<WeaponUpgradeTemplateTable, WeaponUpgradeTemplateList> WeaponUpgradeTemplateTable,
    NetworkDataTable<WeaponBreakThroughTemplateTable, WeaponBreakthroughTemplateData> WeaponBreakThroughTemplateTable,
    NetworkDataTable<RichTextStyleTable, RichTextStyle> RichTextStyleTable,
    NetworkDataTable<ActivityTable, ActivityData> ActivityTable,
    NetworkDataTable<AttributeShowConfigTable, AttributeShowConfigList> AttrShowTable,
    NetworkDataTable<BattlePassTaskGroupTable, BattlePassTaskGroupTableData> BpTaskGroupTable,
    NetworkDataTable<BattlePassTaskLabelTable, BattlePassTaskLabelTableData> BpTaskLabelTable,
    NetworkDataTable<BattlePassSeasonTable, BattlePassSeasonTableData> BattlePassSeasons,
    NetworkDataTable<UsableItemChestTable, UsableItemChestTableData> ItemChests,
    NetworkDataTable<BattlePassConditionTable, BattlePassConditionTableData> BpConditionTable,
    NetworkDataTable<BattlePassLevelTable, BattlePassLevelGroupData> BpLevelTable,
    NetworkDataTable<BattlePassOverrideLevelTable, BattlePassLevelGroupData> BpOverrideLevelTable,
    NetworkDataTable<ItemTypeTable, ItemTypeData> ItemTypeTable,
    NetworkDataTable<ItemShowingTypeTable, ItemShowingTypeData> ShowingTypes,
    NetworkDataTable<ValuableDepot, ValuableDepotData> ValuableDepot,
    NetworkDataTable<CharTypeTable, CharacterType> CharTypeTable,
    NetworkDataTable<TimeRangeTable, TimeRangeData> TimeRangeTable,
    NetworkDataTable<FactoryItemTable, FactoryItemData> FactoryItems,
    NetworkDataTable<FactoryMachineCraftTable, MachineCraftData> MachineCrafts,
    NetworkDataTable<FactoryManualCraftTable, ManualCraftData> ManualCrafts,
    NetworkDataTable<FactoryHubCraftTable, HubCraftData> HubCrafts,
    NetworkDataTable<FactoryBuildingTable, FactoryBuildingData> Buildings,
    NetworkDataTable<FactoryMachineCraftGroupTable, FactoryMachineCraftGroupData> MachineCraftGroups,
    NetworkDataTable<FactoryItemAsMachineCrafterOutcomeTable, FactoryItemListData> ItemAsMachineOutcome,
    NetworkDataTable<FactoryItemAsMachineCrafterIncomeTable, FactoryItemListData> ItemAsMachineIncome,
    NetworkDataTable<FactoryItemAsManualCraftOutcomeTable, FactoryItemListData> ItemAsManualOutcome,
    NetworkDataTable<FactoryItemAsHubCraftOutcomeTable, FactoryItemListData> ItemAsHubOutcome,
    NetworkDataTable<FactoryItemAsHubCraftIncomeTable, FactoryItemListData> ItemAsHubIncome,
    NetworkDataTable<FullBottleTable, FullBottleData> FullBottles)
{
    private async Task PreCacheData<TTable, TData>(NetworkDataTable<TTable, TData> instance, bool brief = false)
        where TTable : DataTable<TTable, TData>
    {
        var target = typeof(TTable).Name;
        try
        {

            await messageService.PostMessageAsync($"Loading {target}");
            await instance.PreCache(brief);
            await messageService.PostMessageAsync($"{target} Loaded");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Load table {target} failed: {ex.Message}");
        }
    }
    
    public async Task PreCacheCommonTable()
    {
        await js.InvokeVoidAsync("importLocalScripts", "IndexDb.js");
        await PreCacheData(Texts);
        await PreCacheData(CharTags);
        await PreCacheData(WpnRecommendations);
        await PreCacheData(Characters, true);
        await PreCacheData(Growths);
        await PreCacheData(Growths);
        await PreCacheData(RewardTable);
        await PreCacheData(ItemTable, true);
        await PreCacheData(WeaponTable, true);
        await PreCacheData(EnemyTable);
        await PreCacheData(BattleTagsTable);
        await PreCacheData(JumpTable);
        await PreCacheData(ProfessionTable);
        await PreCacheData(RichStyleTable);
        await PreCacheData(BpTaskTable);
        await PreCacheData(CharLevelUpTable);
        await PreCacheData(EnemyTypeTable);
        await PreCacheData(AbilityDescTable);
        await PreCacheData(EnemyDisplayInfoTable);
        await PreCacheData(EnemyAttrTemplateTable);
        await PreCacheData(HyperlinkTextTable);
        await PreCacheData(SkillPatchTable);
        await PreCacheData(WeaponUpgradeTemplateTable);
        await PreCacheData(WeaponBreakThroughTemplateTable);
        await PreCacheData(RichTextStyleTable);
        await PreCacheData(ActivityTable);
        await PreCacheData(TimeRangeTable);
        await PreCacheData(AttrShowTable);
        await PreCacheData(CharTypeTable);
        await PreCacheData(BpTaskGroupTable);
        await PreCacheData(BpTaskLabelTable);
        await PreCacheData(BattlePassSeasons);
        await PreCacheData(ItemChests);
        await PreCacheData(BpConditionTable);
        await PreCacheData(BpLevelTable);
        await PreCacheData(BpOverrideLevelTable);
        await PreCacheData(ItemTypeTable);
        await PreCacheData(ShowingTypes);
        await PreCacheData(ValuableDepot);
        await PreCacheData(FactoryItems);
        await PreCacheData(Buildings);
        await PreCacheData(MachineCraftGroups);
        await PreCacheData(MachineCrafts);
        await PreCacheData(ManualCrafts);
        await PreCacheData(HubCrafts);
        await PreCacheData(ItemAsMachineOutcome);
        await PreCacheData(ItemAsMachineIncome);
        await PreCacheData(ItemAsManualOutcome);
        await PreCacheData(ItemAsHubOutcome);
        await PreCacheData(ItemAsHubIncome);
        await PreCacheData(FullBottles);
    }
}