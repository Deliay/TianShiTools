using TianShiTools.Database.Endfield.Data;
using TianShiTools.Gameplay.Abilities;
using TianShiTools.Gameplay.Entities.Equipments.Weapons.Gems;

namespace TianShiTools.Gameplay.Entities.Equipments.Weapons;

public abstract class GameplayWeapon(WeaponBasicTable weaponBasicTable, string weaponId) : IHasAbility
{
    public WeaponBasicData Table => weaponBasicTable[Id];
    public string Id => weaponId;
    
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

    public abstract AbilityContainer GetAbilities();
}
