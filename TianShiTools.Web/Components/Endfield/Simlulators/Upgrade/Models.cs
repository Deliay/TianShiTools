using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.Components.Endfield.Simlulators.Upgrade;

public class ResourcePlan
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public ResourcePlanType Type { get; set; }
    public string TargetId { get; set; } = string.Empty;
    public int CurrentLevel { get; set; } = 1;
    public int TargetLevel { get; set; } = 90;
    public int CurrentBreakthrough { get; set; } = 0;
    public int TargetBreakthrough { get; set; } = 4;
    public List<string> TalentSelections { get; set; } = new();
    public List<int> SkillLevels { get; set; } = new() { 1, 1, 1, 1 };
}

public enum ResourcePlanType
{
    Weapon,
    Operator
}