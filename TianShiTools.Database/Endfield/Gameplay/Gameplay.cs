using Microsoft.Extensions.Caching.Memory;
using TianShiTools.Database.Endfield.Data;
using TianShiTools.Database.Endfield.Gameplay.Template;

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

    public async ValueTask<I18N> LoadI18nAsync(KnownLanguages languages, CancellationToken cancellationToken = default)
    {
        return (await _cache.GetOrCreateAsync(typeof(I18N),
            async _ => await I18N.LoadFromTableCfgFolder(tableCfgPath, languages, cancellationToken),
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
            await LoadTableAsync<GemTagIdTable>(cancellationToken),
            await LoadTableAsync<GemTable>(cancellationToken),
            weaponTable[weaponId]);
    }

    public async ValueTask<GameplayGem> CreateGem(string[] slotIds, CancellationToken cancellationToken = default)
    {
        var gemTable = await LoadTableAsync<GemTable>(cancellationToken);
        return new GameplayGem(slotIds.Select(slotId => gemTable[slotId]).ToArray());
    }

    public async ValueTask<GameplayGem> CreateGem(string[] slotIds, int[] levels, CancellationToken cancellationToken = default)
    {
        var gemTable = await LoadTableAsync<GemTable>(cancellationToken);
        var gem = new GameplayGem(slotIds.Select(slotId => gemTable[slotId]).ToArray());
        gem.SetLevel(levels);
        return gem;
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
            await LoadTableAsync<SkillPatchTable>(cancellationToken),
            characterTable[characterId]);
    }

    public async ValueTask<GameplayCharacter> FromTemplate(
        CharacterTemplate characterTemplate, 
        WeaponTemplate weaponTemplate, 
        GemTemplate gem,
        EquipsTemplate equips,
        CancellationToken cancellationToken = default)
    {
        var chara = await CreateCharacter(characterTemplate.CharacterId, cancellationToken);
        chara.Level = characterTemplate.Level;
        chara.Potential = characterTemplate.Potential;
        chara.Talents = new HashSet<string>(characterTemplate.Talents);
        
        chara.Weapon = await CreateWeapon(weaponTemplate.WeaponId, cancellationToken);
        chara.Weapon.Level = weaponTemplate.Level;
        chara.Weapon.Potential = weaponTemplate.Potential;
        chara.Weapon.BreakthroughLevel = weaponTemplate.BreakthroughLevel;

        chara.Weapon.Gem = await CreateGem(
            gem.Skills.Select(s => s.GemId).ToArray(),
            gem.Skills.Select(s => s.Level).ToArray(),
            cancellationToken);
        
        foreach (var equipTemplate in equips.Equips)
        {
            chara.Equips.CreateEquip(equipTemplate.EquipId, equipTemplate.EnhanceLevels);
        }

        return chara;
    }
}