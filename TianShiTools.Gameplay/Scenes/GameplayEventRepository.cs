namespace TianShiTools.Gameplay.Scenes;

public class GameplayEventRepository()
{
    private readonly OrderedDictionary<int, List<IGameplayEvent>> _events = [];

    public void Add(IGameplayEvent @event)
    {
        if (_events.TryGetValue(@event.Frame, out var events))
            _events[@event.Frame].Add(@event);
        else _events.Add(@event.Frame, [@event]);
    }
    
    public IEnumerable<IGameplayEvent> Events => _events.Values.SelectMany(e => e);
    
    public IEnumerable<IGameplayEvent> this[int index] => _events.GetValueOrDefault(index, []);
}
