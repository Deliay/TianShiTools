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
    NetworkDataTable<SkillPatchTable, SkillData> SkillPatchTable)
{
    public async Task EnterLoadData<TTable, TData>(NetworkDataTable<TTable, TData> instance)
        where TTable : DataTable<TTable, TData>
    {
        var target = typeof(TData).Name;
        await messageService.PostMessageAsync($"Loading {target}");
        await instance.PreCache();
        await messageService.PostMessageAsync($"{target} Loaded");
    }

    public async Task PreCacheCommonTable()
    {
        await js.InvokeVoidAsync("importLocalScripts", "IndexDb.js");
        await EnterLoadData(CharTags);
        await EnterLoadData(WpnRecommendations);
        await EnterLoadData(Characters);
        await EnterLoadData(Growths);
        await EnterLoadData(Growths);
        await EnterLoadData(RewardTable);
        await EnterLoadData(ItemTable);
        await EnterLoadData(WeaponTable);
        await EnterLoadData(EnemyTable);
        await EnterLoadData(BattleTagsTable);
        await EnterLoadData(JumpTable);
        await EnterLoadData(ProfessionTable);
        await EnterLoadData(RichStyleTable);
        await EnterLoadData(BpTaskTable);
        await EnterLoadData(CharLevelUpTable);
        await EnterLoadData(EnemyTypeTable);
        await EnterLoadData(AbilityDescTable);
        await EnterLoadData(EnemyDisplayInfoTable);
        await EnterLoadData(EnemyAttrTemplateTable);
        await EnterLoadData(HyperlinkTextTable);
        await EnterLoadData(SkillPatchTable);
        await EnterLoadData(JumpTable);
        await EnterLoadData(JumpTable);
        await EnterLoadData(JumpTable);
        await EnterLoadData(JumpTable);
        await EnterLoadData(JumpTable);
        await EnterLoadData(JumpTable);
    }
}