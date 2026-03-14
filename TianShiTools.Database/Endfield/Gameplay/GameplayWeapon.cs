using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class GameplayWeapon(
    WeaponBreakThroughTemplateTable weaponBreakThroughTemplateTable,
    WeaponUpgradeTemplateTable weaponUpgradeTemplateTable,
    SkillPatchTable skillPatchTable,
    ItemTable itemTable,
    GemTagIdTable gemTagIdTable,
    GemTable gemTable,
    WeaponBasicData weapon) : IAggregatable
{
    private static int GetBreakthroughMinimalLevel(int nextBreakthroughLevel)
    {
        return nextBreakthroughLevel switch
        {
            0 => 1,
            1 => 20,
            2 => 40,
            3 => 60,
            4 => 80,
            _ => throw new ArgumentOutOfRangeException(nameof(nextBreakthroughLevel), nextBreakthroughLevel, null)
        };
    }
    private static int GetLevelMaxBreakthrough(int nextBreakthroughLevel)
    {
        return nextBreakthroughLevel switch
        {
            < 20 => 0,
            < 40 => 1,
            < 60 => 2,
            < 80 => 3,
            <= 90 => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(nextBreakthroughLevel), nextBreakthroughLevel, null)
        };
    }
    private void UpdateLevel()
    {
        var requiredLevel = GetBreakthroughMinimalLevel(BreakthroughLevel);
        if (Level < requiredLevel)
        {
            Level = requiredLevel;
        }
    }
    private void UpdateBreakthroughLevel()
    {
        var requiredLevel = GetLevelMaxBreakthrough(Level);
        if (BreakthroughLevel < requiredLevel)
        {
            BreakthroughLevel = requiredLevel;
        }
    }

    public int Level
    {
        get;
        set
        {
            field = Math.Min(90, Math.Max(1, value));
            UpdateBreakthroughLevel();
        }
    } = 1;

    public int Potential
    {
        get;
        set => field = Math.Min(5, Math.Max(1, value));
    } = 0;

    public int BreakthroughLevel
    {
        get;
        set
        {
            field = Math.Min(4, Math.Max(0, value));
            UpdateLevel();
        }
    } = 0;

    public GameplayGem? Gem { get; set; }

    public GameplayGem GetStableGem()
    {
        var gems = weapon.weaponSkillList
            .Select((skillId) => skillPatchTable[skillId])
            .Select((skill) => gemTagIdTable[skill.GetBlankData().tagId])
            .Select((gemId) => gemTable[gemId])
            .ToArray();
        var gem = new GameplayGem(gems);
        gem.SetLevel([6, 6, 3]);
        return gem;
    }
    
    public IEnumerable<SkillPatchData> GetWeaponSkills()
    {
        var breakthroughTemplate = weaponBreakThroughTemplateTable[weapon]
            .GetBoundsDataByBreakthroughLevel(BreakthroughLevel);
        return weapon.weaponSkillList
            .Select(skillId => skillPatchTable[skillId])
            .Select((skill, index) => skill.GetPatchData(
                breakthroughTemplate[index],
                Gem?.GemLevelByTagId(skill.GetBlankData().tagId) ?? 0))
            .ToArray();
    }
    
    public AttributeContainer Aggregate()
    {
        var container = new AttributeContainer();

        var (baseAtk, _, _, _) = weaponUpgradeTemplateTable[weapon.levelTemplateId].list.First(t => t.weaponLv == Level);
        container.Add(
            itemTable[weapon.weaponId].name.ToSource("Weapon"),
            new AttributeModifier(AttributeType.Atk, baseAtk, ModifierType.BaseAddition));
        
        foreach (var skillPatchData in GetWeaponSkills())
        {
            if (skillPatchData.tagId.StartsWith("attr_"))
            {
                container.AddRange(skillPatchData.skillName.ToSource("Weapon_Skill"), skillPatchData.blackboard);
            }
            else
            {
                container.AddSkill(skillPatchData.skillName.ToSource(), skillPatchData);
            }
        }
        return container;
    }
}