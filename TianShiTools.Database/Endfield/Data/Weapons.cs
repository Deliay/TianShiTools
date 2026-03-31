namespace TianShiTools.Database.Endfield.Data;

public enum WeaponType
{
    Sword = 1,
    Wand = 2,
    Claymores = 3,
    Lance = 5,
    Pistol = 6,
}

public static class WeaponTypeExtensions
{
    extension(WeaponType type)
    {
        public string Avatar => $"icon_weapontype_{(int)type:0#}";
    }
}

public readonly record struct WeaponBasicData(
    string breakthroughTemplateId,
    I18nRef engName,
    string levelTemplateId,
    int maxLv,
    string modelPath,
    string[] potentialUpItemList,
    int rarity,
    string talentTemplateId,
    I18nRef weaponDesc,
    string weaponId,
    string weaponPotentialSkill,
    string[] weaponSkillList,
    WeaponType weaponType
)
{
    public static int GetBreakthroughMinimalLevel(int breakthroughLevel)
    {
        return breakthroughLevel switch
        {
            1 => 1,
            2 => 20,
            3 => 40,
            4 => 60,
            5 => 80,
            _ => throw new ArgumentOutOfRangeException(nameof(breakthroughLevel), breakthroughLevel, null)
        };
    }
    public static int GetLevelMaxBreakthrough(int level)
    {
        return level switch
        {
            < 20 => 1,
            < 40 => 2,
            < 60 => 3,
            < 80 => 4,
            <= 90 => 5,
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, null)
        };
    }
}

public class WeaponBasicTable : DataTable<WeaponBasicTable, WeaponBasicData>;

public readonly record struct SkillLevelBound(
    int lowerBound,
    int upperBound
);

public readonly record struct WeaponBreakthroughTemplateDataList(
    ItemStack[] breakItemList,
    int breakthroughGold,
    int breakthroughLv,
    int breakthroughShowLv,
    SkillLevelBound[] skillLevelBounds
)
{
    public SkillLevelBound this[int index] => skillLevelBounds[index];
}

public readonly record struct WeaponBreakthroughTemplateData(
    WeaponBreakthroughTemplateDataList[] list
)
{
    public WeaponBreakthroughTemplateDataList GetBoundsDataByWeaponLevel(int level)
    {
        return list.OrderByDescending(data => data.breakthroughLv < level).First();
    }
    public WeaponBreakthroughTemplateDataList GetBoundsDataByBreakthroughLevel(int level)
    {
        return list.OrderByDescending(data => data.breakthroughShowLv == level).First();
    }
}

public class WeaponBreakThroughTemplateTable
    : DataTable<WeaponBreakThroughTemplateTable, WeaponBreakthroughTemplateData>
{
    public WeaponBreakthroughTemplateData this[WeaponBasicData index]
        => base[index.breakthroughTemplateId];
}

public readonly record struct WeaponExpItem(
    string expItemId,
    int itemExp,
    int weaponExp,
    double weaponExpConvertRatio);

public class WeaponExpItemTable : DataTable<WeaponExpItemTable, WeaponExpItem>;

public readonly record struct WeaponPotentialUpItem(
    string itemId,
    string[] weaponIds);

public class WeaponPotentialUpItemTable : DataTable<WeaponPotentialUpItemTable, WeaponPotentialUpItem>;


public readonly record struct SkillLevelExtraBound(
    int lowerBound,
    int upperBound
);

public readonly record struct WeaponTalentTemplateDataList(
    SkillLevelExtraBound[] skillLevelExtraBounds,
    int talentLv
);

public readonly record struct WeaponTalentTemplateData(
    WeaponTalentTemplateDataList[] list
);

public class WeaponTalentTemplateTable : DataTable<WeaponTalentTemplateTable, WeaponTalentTemplateData>;

public readonly record struct WeaponUpgradeTemplateSumList(
    int lvUpExpSum,
    int lvUpGoldSum,
    int weaponLv
);

public readonly record struct WeaponUpgradeTemplateSumData(
    WeaponUpgradeTemplateSumList[] list
)
{
    public WeaponUpgradeTemplateSumList Lv(int level) => list.First(i => i.weaponLv == level);
}

public class WeaponUpgradeTemplateSumTable : DataTable<WeaponUpgradeTemplateSumTable, WeaponUpgradeTemplateSumData>;

public readonly record struct WeaponUpgradeTemplateTableData(
    int baseAtk,
    int lvUpExp,
    int lvUpGold,
    int weaponLv
);

public readonly record struct WeaponUpgradeTemplateList(
    WeaponUpgradeTemplateTableData[] list)
{
    public WeaponUpgradeTemplateTableData Lv(int level) => list.First(i => i.weaponLv == level);
}

public class WeaponUpgradeTemplateTable : DataTable<WeaponUpgradeTemplateTable, WeaponUpgradeTemplateList>;
