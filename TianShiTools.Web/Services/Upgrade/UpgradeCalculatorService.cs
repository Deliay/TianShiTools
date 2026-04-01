using TianShiTools.Database.Endfield.Data;
using TianShiTools.Web.Components.Endfield.Items;

namespace TianShiTools.Web.Services.Upgrade;

public class UpgradeCalculatorService(
    CharGrowthTable growths, 
    CharLevelUpTable charLevelUpTable, 
    ItemTable items,
    WeaponBasicTable weapons,
    WeaponUpgradeTemplateSumTable weaponUpgradeSumTable,
    WeaponBreakThroughTemplateTable weaponBreakthroughTable)
{
    public IEnumerable<ItemStack> GetOperatorResources(OperatorUpgradePlan plan)
    {
        var growth = growths[plan.CharacterId];
        var skills = growth.skillLevelUp
            .Where(r => plan.SkillGroupLevels.ContainsKey(r.skillGroupId) && plan.SkillGroupLevels[r.skillGroupId] >= r.level)
            .SelectMany(r => r.itemBundle.Append(ItemStack.Gold(r.goldCost)));
        
        var talents = plan.WillUnlockedTalents.SelectMany(t => growth.talentNodeMap[t].requiredItem);
        
        var expAndGolds = Enumerable.Range(1, Math.Max(89, plan.TargetLevel))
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

    public IEnumerable<ItemStack> GetWeaponResources(WeaponUpgradePlan plan)
    {
        var weapon = weapons[plan.WeaponId];
        var exp = weaponUpgradeSumTable[weapon.levelTemplateId].Lv(plan.TargetLevel);
        var breakthrough = weaponBreakthroughTable[weapon.breakthroughTemplateId]
            .GetBoundsDataByBreakthroughLevel(plan.TargetBreakthrough);

        return
        [
            ItemStack.Gold(exp.lvUpGoldSum),
            ..breakthrough.breakItemList,
            ..ItemStack.GetWeaponExpItems(exp.lvUpExpSum)
        ];
    }
    
    public IEnumerable<ItemStack> GetAllResources(IEnumerable<IUpgradePlans> plans)
    {
        return plans.SelectMany(p => p switch
        {
            OperatorUpgradePlan op => GetOperatorResources(op),
            WeaponUpgradePlan weapon => GetWeaponResources(weapon),
            _ => throw new NotImplementedException(),
        }).Merge().OrderByDescending(i => items[i.id].rarity);
    }
}