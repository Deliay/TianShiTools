using TianShiTools.Gameplay.Scenes.Events;

namespace TianShiTools.Gameplay.Scenes.Handlers.Character;

public class InitializeCharacterOnAdded : IGameplayEventHandler<CharacterAddToSceneEvent>
{
    public void Handle(GameplayScene scene, CharacterAddToSceneEvent gameplayEvent)
    {
        var container = scene.AbilityContainers[gameplayEvent.Character];
        // add attributes
        foreach (var containerSkill in container.Skills)
        {
        }
    }
}