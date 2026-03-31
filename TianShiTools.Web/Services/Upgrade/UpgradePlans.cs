using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.Services.Upgrade;

public class OperatorUpgradePlan(string characterId)
{
    public string CharacterId => characterId;
    public int TargetLevel { get; set; } = 80;
    public int TargetBreakthrough { get; set; } = 4;
    public HashSet<string> WillUnlockedTalents { get; set; } = [];
    public Dictionary<string, int> SkillGroupLevels { get; set; } = [];

    public override bool Equals(object? obj)
    {
        return obj is OperatorUpgradePlan p ? Equals(p) : this == obj;
    }

    private bool Equals(OperatorUpgradePlan other)
    {
        return CharacterId == other.CharacterId;
    }

    public override int GetHashCode()
    {
        return CharacterId.GetHashCode();
    }
}

public class WeaponUpgradePlan
{
    public required string WeaponId { get; init; }
    public int TargetLevel { get; set; } = 80;
    public int TargetBreakthrough { get; set; } = 5;

    public override bool Equals(object? obj)
    {
        return obj is WeaponUpgradePlan p ? Equals(p) : this == obj;
    }

    public override int GetHashCode()
    {
        return WeaponId.GetHashCode();
    }

    private bool Equals(WeaponUpgradePlan other)
    {
        return WeaponId == other.WeaponId;
    }
}
    