namespace TianShiTools.Gameplay.Scenes;

public interface IGameplayEventHandler
{
    bool CheckEnabledStatus(GameplayScene scene);
}

public interface IGameplayEventHandler<in T> where T : IGameplayEvent
{
    void Handle(GameplayScene scene, T gameplayEvent);
}
