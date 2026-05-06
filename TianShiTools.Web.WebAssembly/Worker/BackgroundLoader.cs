using BlazorWorker.WorkerCore;
using Microsoft.JSInterop;
using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Worker;

public class BackgroundLoader(IJSRuntime js, 
    IWorkerMessageService messageService,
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
    NetworkI18NTable I18N)
{
    private async Task PreCacheData<TTable, TData>(NetworkDataTable<TTable, TData> instance, bool brief = false)
        where TTable : DataTable<TTable, TData>
    {
        var target = typeof(TData).Name;
        await messageService.PostMessageAsync($"Loading {target}");
        await instance.PreCache(brief);
        await messageService.PostMessageAsync($"{target} Loaded");
    }
    
    public async Task PreCacheCommonTable()
    {
        await js.InvokeVoidAsync("importLocalScripts", "IndexDb.js");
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
    }
}