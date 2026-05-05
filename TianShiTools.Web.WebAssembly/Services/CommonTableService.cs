using Microsoft.Extensions.Caching.Memory;
using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Services;

public class CommonTableServicedeprecated(
    NetworkDataTable<CharBattleTagTable, I18nRef> battleTagsTable,
    NetworkDataTable<SystemJumpTable, SystemJumpTableData> jumpTableTable,
    NetworkDataTable<CharProfessionTable, CharProfession> professionTable,
    NetworkDataTable<RichTextStyleTable, RichTextStyle> richStyleTable,
    NetworkDataTable<BattlePassTaskTable, BattlePassTaskTableData> bpTaskTable,
    NetworkDataTable<CharLevelUpTable, CharacterLevelUp> charLevelUpTable,
    NetworkDataTable<DisplayEnemyTypeTable, DisplayEnemyTypeData> enemyTypeTable,
    NetworkDataTable<RewardTable, RewardTableData> rewardTable,
    NetworkDataTable<ItemTable, ItemData> itemTable,
    NetworkDataTable<WeaponBasicTable, WeaponBasicData> weaponTable,
    NetworkDataTable<EnemyTable, EnemyData> enemyTable,
    IMemoryCache cache)
{
    private static readonly string BattleTagsKey = "common_battletags";
    private static readonly string JumpTableKey = "common_jumptable";
    private static readonly string CharProfessionTableKey = "common_professionTable";
    private static readonly string RichStyleTableKey = "common_richStyleTable";
    private static readonly string BpTaskTableKey = "common_BpTaskTable";
    private static readonly string CharLevelUpTableKey = "common_charLevelUpTable";
    private static readonly string EnemyTypeTableKey = "common_enemyTypeTable";
    private static readonly string RewardTableKey = "common_rewardTable";
    private static readonly string ItemTableKey = "common_itemTable";
    private static readonly string WeaponTableKey = "common_weaponTable";
    private static readonly string WeaponBriefTableKey = "common_weaponBriefTable";
    private static readonly string EnemyTableKey = "common_enemyTable";

    private readonly MemoryCacheEntryOptions _cacheOptions = new()
    {
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };

    public async ValueTask<IReadOnlyDictionary<string, I18nRef>> GetBattleTagsAsync()
    {
        return (await cache.GetOrCreateAsync(BattleTagsKey, async _ => await battleTagsTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, SystemJumpTableData>> GetJumpTableAsync()
    {
        return (await cache.GetOrCreateAsync(JumpTableKey, async _ => await jumpTableTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, CharProfession>> GetCharProfessionTableAsync()
    {
        return (await cache.GetOrCreateAsync(CharProfessionTableKey, async _ => await professionTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, RichTextStyle>> RichStyleTableAsync()
    {
        return (await cache.GetOrCreateAsync(RichStyleTableKey, async _ => await richStyleTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, BattlePassTaskTableData>> GetBpTaskTableAsync()
    {
        return (await cache.GetOrCreateAsync(BpTaskTableKey, async _ => await bpTaskTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, CharacterLevelUp>> GetCharLevelUpTableKeyAsync()
    {
        return (await cache.GetOrCreateAsync(CharLevelUpTableKey, async _ => await charLevelUpTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, DisplayEnemyTypeData>> GetEnemyTypeTableAsync()
    {
        return (await cache.GetOrCreateAsync(EnemyTypeTableKey, async _ => await enemyTypeTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, RewardTableData>> GetRewardTableAsync()
    {
        return (await cache.GetOrCreateAsync(RewardTableKey, async _ => await rewardTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, ItemData>> GetItemBriefTableAsync()
    {
        return (await cache.GetOrCreateAsync(ItemTableKey, async _ => (await itemTable.GetBriefAllAsync())
            .ToDictionary(k => k.id, k => k), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, WeaponBasicData>> GetWeaponAsync()
    {
        return (await cache.GetOrCreateAsync(WeaponTableKey, async _ => await weaponTable.GetAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IEnumerable<WeaponBasicData>> GetWeaponBriefAsync()
    {
        return (await cache.GetOrCreateAsync(WeaponBriefTableKey, async _ => await weaponTable.GetBriefAllAsync(), _cacheOptions))!;
    }

    public async ValueTask<IReadOnlyDictionary<string, EnemyData>> GetEnemyAsync()
    {
        return (await cache.GetOrCreateAsync(EnemyTableKey, async _ => await enemyTable.GetAllAsync(), _cacheOptions))!;
    }
}
