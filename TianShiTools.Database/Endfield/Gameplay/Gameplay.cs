using Microsoft.Extensions.Caching.Memory;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class Gameplay(string tableCfgPath)
{
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());

    private readonly MemoryCacheEntryOptions _defaultCacheEntryOptions = new()
    {
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };
    
    public async ValueTask<TSelf> LoadTableAsync<TSelf>(CancellationToken cancellationToken = default) where TSelf : IDataTableInFile<TSelf>
    {
        return (await _cache.GetOrCreateAsync(typeof(TSelf),
            async _ => await TSelf.LoadFromTableCfgFolder(tableCfgPath, cancellationToken),
            _defaultCacheEntryOptions))!;
    }

    public async ValueTask<I18N<TLanguage>> LoadI18nAsync<TLanguage>(CancellationToken cancellationToken = default)
        where TLanguage : ILocale
    {
        return (await _cache.GetOrCreateAsync(typeof(I18N<TLanguage>),
            async _ => await I18N<TLanguage>.LoadFromTableCfgFolder(tableCfgPath, cancellationToken),
            _defaultCacheEntryOptions))!;
    }

    public async ValueTask<GameplayEtherBuffer> CreateBufferAsync(string bufferId,
        CancellationToken cancellationToken = default)
    {
        return new GameplayEtherBuffer(
            await LoadTableAsync<EtherSubmitBuffShowTable>(cancellationToken),
            await LoadTableAsync<EtherSubmitGlobalEffectTable>(cancellationToken),
            bufferId);
    }

    public async ValueTask<GameplayWeapon> CreateWeapon(string weaponId, CancellationToken cancellationToken = default)
    {
        var weaponTable = await LoadTableAsync<WeaponBasicTable>(cancellationToken);
        return new GameplayWeapon(
            await LoadTableAsync<WeaponBreakThroughTemplateTable>(cancellationToken),
            await LoadTableAsync<WeaponUpgradeTemplateTable>(cancellationToken),
            await LoadTableAsync<SkillPatchTable>(cancellationToken),
            await LoadTableAsync<ItemTable>(cancellationToken),
            weaponTable[weaponId]);
    }

    public async ValueTask<GameplayGem> CreateGem(string[] slotIds, CancellationToken cancellationToken = default)
    {
        var gemTable = await LoadTableAsync<GemTable>(cancellationToken);
        return new GameplayGem(slotIds.Select(slotId => gemTable[slotId]).ToArray());
    }

    public async ValueTask<GameplayCharacter> CreateCharacter(string characterId,
        CancellationToken cancellationToken = default)
    {
        var characterTable = await LoadTableAsync<CharacterTable>(cancellationToken);
        return new GameplayCharacter(
            await LoadTableAsync<CharacterPotentialTable>(cancellationToken),
            await LoadTableAsync<PotentialTalentEffectTable>(cancellationToken),
            await LoadTableAsync<CharGrowthTable>(cancellationToken),
            await LoadTableAsync<EquipSuitTable>(cancellationToken),
            await LoadTableAsync<EquipTable>(cancellationToken),
            await LoadTableAsync<ItemTable>(cancellationToken),
            characterTable[characterId]);
    }
}