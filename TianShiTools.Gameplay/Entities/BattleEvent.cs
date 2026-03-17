namespace TianShiTools.Gameplay.Entities;

public interface IBattleEvent
{
    public IEntity Source { get; set; }
    public IEntity Target { get; set; }
}
