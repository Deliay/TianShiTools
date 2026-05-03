using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;
using TianShiTools.Web.WebAssembly.Components;

namespace TianShiTools.Web.WebAssembly.Services;

public class UpgradeCalculatorService(
    NetworkDataTable<CharGrowthTable, CharacterGrowth> growths,
    CommonTableService commonTableService,
    NetworkDataTable<WeaponBasicTable, WeaponBasicData> weapons,
    NetworkDataTable<WeaponUpgradeTemplateSumTable, WeaponUpgradeTemplateSumData> weaponUpgradeSumTable,
    NetworkDataTable<WeaponBreakThroughTemplateTable, WeaponBreakthroughTemplateData> weaponBreakthroughTable)
{
    public async ValueTask<IEnumerable<ItemStack>> GetOperatorResourcesAsync(OperatorUpgradePlan plan)
    {
        var charLevelUpTable = await commonTableService.GetCharLevelUpTableKeyAsync();
        var growth = await growths.GetValueAsync(plan.CharacterId);
        var skills = growth.skillLevelUp
            .Where(r => plan.SkillGroupLevels.ContainsKey(r.skillGroupId) && plan.SkillGroupLevels[r.skillGroupId] >= r.level)
            .SelectMany(r => r.itemBundle.Append(ItemStack.Gold(r.goldCost)));
        
        var talents = plan.WillUnlockedTalents.SelectMany(t => growth.talentNodeMap[t].requiredItem);
        var expAndGolds = Enumerable.Range(1, Math.Min(90, plan.TargetLevel) - 1)
            .Select(i => (level: i, req: charLevelUpTable[i.ToString()]))
            .GroupBy(i => i.level < 60)
            .Select(g => (isLess60: g.Key, total: g.Aggregate((exp: 0, gold: 0), (acc, curr) => (curr.req.exp + acc.exp, curr.req.gold + acc.gold))))
            .SelectMany(i => (i.isLess60 
                    ? ItemStack.GetOperatorExpItemsLessLv60(i.total.exp) 
                    : ItemStack.GetOperatorExpItemsGreaterLv60(i.total.exp))
                .Append(ItemStack.Gold(i.total.gold)));
        
        return
        [
            ..skills,
            ..talents,
            ..expAndGolds,
        ];
    }

    public async ValueTask<IEnumerable<ItemStack>> GetWeaponResourcesAsync(WeaponUpgradePlan plan)
    {
        var weapon = await weapons.GetValueAsync(plan.WeaponId);
        var exp = await weaponUpgradeSumTable.GetValueAsync(weapon.levelTemplateId);
        var breakthrough = await weaponBreakthroughTable.GetValueAsync(weapon.breakthroughTemplateId);
        var breakthroughItems = breakthrough.list.Where(i => i.breakthroughShowLv <= plan.TargetBreakthrough)
            .SelectMany(i => i.breakItemList.Append(ItemStack.Gold(i.breakthroughGold)));

        return
        [
            ItemStack.Gold(exp.Lv(plan.TargetLevel).lvUpGoldSum),
            ..breakthroughItems,
            ..ItemStack.GetWeaponExpItems(exp.Lv(plan.TargetLevel).lvUpExpSum)
        ];
    }

    private async IAsyncEnumerable<IEnumerable<ItemStack>> GetAllResourcesCoreAsync(IEnumerable<IUpgradePlans> plans)
    {
        foreach (var plan in plans)
        {
            yield return plan switch
            {
                OperatorUpgradePlan op => await GetOperatorResourcesAsync(op),
                WeaponUpgradePlan weapon => await GetWeaponResourcesAsync(weapon),
                _ => throw new NotImplementedException(),
            };
        }
    }
    
    public async Task<IEnumerable<ItemStack>> GetAllResourcesAsync(IEnumerable<IUpgradePlans> plans)
    {
        var itemDict = await commonTableService.GetItemBriefTableAsync();
        return await GetAllResourcesCoreAsync(plans)
            .SelectMany(i => i)
            .Merge()
            .SortByItemRarity(itemDict).ToListAsync();
    }
}