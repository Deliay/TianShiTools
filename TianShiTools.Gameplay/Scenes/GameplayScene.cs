using Microsoft.Extensions.DependencyInjection;
using TianShiTools.Gameplay.Entities.Characters;
using TianShiTools.Gameplay.Scenes.Events;

namespace TianShiTools.Gameplay.Scenes;

public class GameplayScene(GameplayEventDispatcher dispatcher)
{
    private readonly List<GameplayCharacter> _characters = [];
    public IEnumerable<GameplayCharacter> Characters => _characters;

    private int _currentFrame = 0;
    
    private void RefreshDispatcherHandlerMap()
    {
        dispatcher.UpdateHandlers(this);
    }
    
    public void AddCharacter(GameplayCharacter character)
    {
        _characters.Add(character);
        dispatcher.InvokeEvent(this, new CharacterAddToSceneEvent(_currentFrame, character));
    }
}