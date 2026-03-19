using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace TianShiTools.Gameplay.Scenes;

public delegate void GameplayEventInvoker(
    IGameplayEventHandler handler, 
    GameplayScene scene,
    IGameplayEvent gameplayEvent);

public static class EventInvokerHelper
{
    private static readonly Dictionary<Type, GameplayEventInvoker>
        EventHandlerInvokers = [];
    
    public static GameplayEventInvoker BuildInvoker(IGameplayEventHandler handler)
    {
        var handlerType = handler.GetType().GetInterfaces()
            .First(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IGameplayEventHandler<>));
        var eventType = handler.GetType().GenericTypeArguments[0];
        
        if (EventHandlerInvokers.TryGetValue(handlerType, out var invoker)) return invoker;
        
        var argHandler = Expression.Parameter(typeof(IGameplayEventHandler));
        var argScene = Expression.Parameter(typeof(GameplayScene));
        var argEvent =  Expression.Parameter(typeof(IGameplayEvent));

        var handleMethod = handlerType.GetMethod(nameof(IGameplayEventHandler<>.Handle))
                           ?? throw new NullReferenceException();
        
        // (T) event
        var castExpr = Expression.Convert(argEvent, eventType);
        // handler.Handle(scene, (T) event)
        var callExpr = Expression.Call(argHandler, handleMethod, argScene, castExpr);
        // (scene, event) => handler.Handle(scene, (T) event)
        invoker = Expression.Lambda<GameplayEventInvoker>(
            callExpr, argHandler, argScene, argEvent).Compile();
        EventHandlerInvokers.Add(eventType, invoker);

        return invoker;
    }

    public static bool TryGetEventTypeInvoker(Type eventType, [NotNullWhen(true)] out GameplayEventInvoker? invoker)
    {
        return EventHandlerInvokers.TryGetValue(eventType, out invoker);
    }
}