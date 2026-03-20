using Microsoft.Extensions.DependencyInjection;
using TianShiTools.Gameplay.Abilities;
using TianShiTools.Gameplay.Entities;
using TianShiTools.Gameplay.Entities.Characters;
using TianShiTools.Gameplay.Scenes.Events;

namespace TianShiTools.Gameplay.Scenes;

public class GameplayScene(GameplayEventDispatcher dispatcher)
{
    private readonly List<GameplayCharacter> _characters = [];
    public IEnumerable<GameplayCharacter> Characters => _characters;
    private readonly Dictionary<IEntity, AbilityContainer> _abilityContainers = []; 
    public IReadOnlyDictionary<IEntity, AbilityContainer> AbilityContainers => _abilityContainers;

    private int _currentFrame = 0;
    
    private void RefreshDispatcherHandlerMap()
    {
        dispatcher.UpdateHandlers(this);
    }
    
    public void AddCharacter(GameplayCharacter character)
    {
        _characters.Add(character);
        _abilityContainers.Add(character, character.GetAbilities());
        dispatcher.InvokeEvent(this, new CharacterAddToSceneEvent(_currentFrame, character));
    }
}