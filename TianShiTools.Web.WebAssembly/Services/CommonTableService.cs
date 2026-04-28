using Microsoft.Extensions.Caching.Memory;
using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Services;

public class CommonTableService(
    NetworkDataTable<CharBattleTagTable, I18nRef> battleTagsTable,
    NetworkDataTable<SystemJumpTable, SystemJumpTableData> jumpTableTable,
    NetworkDataTable<CharProfessionTable, CharProfession> professionTable,
    NetworkDataTable<RichTextStyleTable, RichTextStyle> richStyleTable,
    IMemoryCache cache)
{
    private static readonly string BattleTagsKey = "common_battletags";
    private static readonly string JumpTableKey = "common_jumptable";
    private static readonly string CharProfessionTableKey = "common_professionTable";
    private static readonly string RichStyleTableKey = "common_richStyleTable";

    public async ValueTask<IReadOnlyDictionary<string, I18nRef>> GetBattleTagsAsync()
    {
        return await cache.GetOrCreateAsync(BattleTagsKey, async _ =>
        {
            return await battleTagsTable.GetAllAsync();
        })!;
    }

    public async ValueTask<IReadOnlyDictionary<string, SystemJumpTableData>> GetJumpTableAsync()
    {
        return await cache.GetOrCreateAsync(JumpTableKey, async _ =>
        {
            return await jumpTableTable.GetAllAsync();
        })!;
    }

    public async ValueTask<IReadOnlyDictionary<string, CharProfession>> GetCharProfessionTableAsync()
    {
        return await cache.GetOrCreateAsync(CharProfessionTableKey, async _ =>
        {
            return await professionTable.GetAllAsync();
        })!;
    }

    public async ValueTask<IReadOnlyDictionary<string, RichTextStyle>> RichStyleTableAsync()
    {
        return await cache.GetOrCreateAsync(RichStyleTableKey, async _ =>
        {
            return await richStyleTable.GetAllAsync();
        })!;
    }
}