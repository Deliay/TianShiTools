using TianShiTools.Gameplay.Entities.Characters;

namespace TianShiTools.Gameplay.Scenes.Events;

public record CharacterAddToSceneEvent(int Frame, GameplayCharacter Character) : IGameplayEvent;
