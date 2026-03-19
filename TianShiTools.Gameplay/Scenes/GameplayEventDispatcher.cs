namespace TianShiTools.Gameplay.Scenes;

public class GameplayEventDispatcher
{
    private static Dictionary<Type, List<IGameplayEventHandler>> BuildEventHandlers(IEnumerable<IGameplayEventHandler> eventHandlers)
    {
        return eventHandlers
            .Select(t => t.GetType().GetInterfaces()
                .Where(i => i.IsGenericType && i.IsAssignableTo(typeof(IGameplayEventHandler)))
                .Where(i => i.GenericTypeArguments.Length == 1)
                .Select(i => i.GenericTypeArguments[0])
                .Select(i => (i, t))
                .First())
            .GroupBy(p => p.i)
            .ToDictionary(p => p.Key, p => p.Select(i => i.t).ToList());
    }

    private IReadOnlyDictionary<Type, List<IGameplayEventHandler>> BuildStableEventHandlers(GameplayScene gameplayScene)
    {
        return BuildEventHandlers(_eventHandlers.Where(h => h.CheckEnabledStatus(gameplayScene)));
    }

    private IReadOnlyDictionary<Type, List<IGameplayEventHandler>> _currentHandlers =
        new Dictionary<Type, List<IGameplayEventHandler>>();

    private readonly GameplayEventRepository _repository;
    private readonly IEnumerable<IGameplayEventHandler> _eventHandlers;

    public GameplayEventDispatcher(GameplayEventRepository repository,
        IEnumerable<IGameplayEventHandler> eventHandlers)
    {
        _repository = repository;
        
        var handlers = eventHandlers.ToList();
        _eventHandlers = handlers;
        
        foreach (var handler in handlers)
        {
            EventInvokerHelper.BuildInvoker(handler);
        }
    }

    public void UpdateHandlers(GameplayScene scene)
    {
        _currentHandlers = BuildStableEventHandlers(scene);
    }

    public void InvokeEvent(GameplayScene scene, IGameplayEvent gameplayEvent)
    {
        _repository.Add(gameplayEvent);
        if (!_currentHandlers.TryGetValue(gameplayEvent.GetType(), out var handlers)) return;
        if (!EventInvokerHelper.TryGetEventTypeInvoker(gameplayEvent.GetType(), out var invoker))
            throw new InvalidOperationException("Oops! Something went wrong!");

        foreach (var handler in handlers)
        {
            invoker(handler, scene, gameplayEvent);
        }
    }
}
