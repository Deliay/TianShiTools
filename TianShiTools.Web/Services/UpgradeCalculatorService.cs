using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Entities.Equipments.Weapons;
using TianShiTools.Web.Components.Endfield.Items;

namespace TianShiTools.Web.Services;

public class UpgradeCalculatorService
{
    private readonly WeaponUpgradeTemplateSumTable _weaponUpgradeSumTable;
    private readonly WeaponUpgradeTemplateTable _weaponUpgradeTable;
    private readonly CharGrowthTable _charGrowthTable;
    private readonly ItemTable _itemTable;
    private readonly WeaponBasicTable _weaponBasicTable;

    public UpgradeCalculatorService(
        WeaponUpgradeTemplateSumTable weaponUpgradeSumTable,
        WeaponUpgradeTemplateTable weaponUpgradeTable,
        CharGrowthTable charGrowthTable,
        ItemTable itemTable,
        WeaponBasicTable weaponBasicTable)
    {
        _weaponUpgradeSumTable = weaponUpgradeSumTable;
        _weaponUpgradeTable = weaponUpgradeTable;
        _charGrowthTable = charGrowthTable;
        _itemTable = itemTable;
        _weaponBasicTable = weaponBasicTable;
    }

    public IEnumerable<ItemStack> CalculateWeaponUpgradeResources(string weaponId, int currentLevel, int targetLevel, int currentBreakthrough, int targetBreakthrough)
    {
        if (!_weaponBasicTable.ContainsKey(weaponId))
            return Enumerable.Empty<ItemStack>();

        var weapon = _weaponBasicTable[weaponId];
        var levelTemplateId = weapon.levelTemplateId;

        if (!_weaponUpgradeSumTable.ContainsKey(levelTemplateId))
            return Enumerable.Empty<ItemStack>();

        var upgradeSum = _weaponUpgradeSumTable[levelTemplateId];

        // Calculate resources needed for level upgrade
        var currentExpSum = upgradeSum.Lv(currentLevel).lvUpExpSum;
        var targetExpSum = upgradeSum.Lv(targetLevel).lvUpExpSum;
        var expNeeded = targetExpSum - currentExpSum;

        var currentGoldSum = upgradeSum.Lv(currentLevel).lvUpGoldSum;
        var targetGoldSum = upgradeSum.Lv(targetLevel).lvUpGoldSum;
        var goldNeeded = targetGoldSum - currentGoldSum;

        // Calculate resources needed for breakthrough
        // TODO: Add breakthrough calculation logic

        var items = new List<ItemStack>();

        if (goldNeeded > 0)
        {
            items.Add(new ItemStack("item_gold", goldNeeded));
        }

        if (expNeeded > 0)
        {
            // Convert exp to exp cards
            var highCards = expNeeded / 10000;
            var remaining = expNeeded % 10000;
            var midCards = remaining / 1000;
            remaining = remaining % 1000;
            var lowCards = (remaining + 199) / 200; // Round up

            if (highCards > 0)
                items.Add(new ItemStack("item_weapon_expcard_high", highCards));
            if (midCards > 0)
                items.Add(new ItemStack("item_weapon_expcard_mid", midCards));
            if (lowCards > 0)
                items.Add(new ItemStack("item_weapon_expcard_low", lowCards));
        }

        return items;
    }

    public IEnumerable<ItemStack> CalculateOperatorUpgradeResources(string characterId, int currentLevel, int targetLevel, 
        int currentBreakthrough, int targetBreakthrough, List<string> selectedTalents, List<int> skillLevels)
    {
        if (!_charGrowthTable.ContainsKey(characterId))
            return Enumerable.Empty<ItemStack>();

        var growth = _charGrowthTable[characterId];
        var items = new List<ItemStack>();

        // Calculate level upgrade resources
        // TODO: Implement operator level upgrade calculation
        // This would involve looking up character level up tables

        // Calculate talent upgrade resources
        foreach (var talentId in selectedTalents)
        {
            if (growth.charBreakCostMap.TryGetValue(talentId, out var breakCost))
            {
                items.AddRange(breakCost.requiredItem);
            }
        }

        // Calculate skill upgrade resources
        for (int i = 0; i < skillLevels.Count; i++)
        {
            var skillLevel = skillLevels[i];
            if (skillLevel > 1) // Level 1 is base level
            {
                var skillGroup = growth.skillGroupMap.Values.ElementAtOrDefault(i);
                if (skillGroup != null)
                {
                    var skillCosts = growth.skillLevelUp
                        .Where(lv => lv.skillGroupId == skillGroup.skillGroupId && lv.level <= skillLevel)
                        .SelectMany(lv => lv.itemBundle.Append(new ItemStack("item_gold", lv.goldCost)));
                    items.AddRange(skillCosts);
                }
            }
        }

        return items.Merge();
    }
}