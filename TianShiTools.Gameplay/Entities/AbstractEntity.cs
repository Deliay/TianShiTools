using TianShiTools.Gameplay.Abilities;

namespace TianShiTools.Gameplay.Entities;

public abstract class AbstractEntity : IEntity, IHasMetadata, IHasAbility
{
    private readonly Dictionary<string, object?> _metadata = [];
    
    public void AddMetadata<T>(string key, T? value)
    {
        _metadata.Add(key, value);
    }

    public void RemoveMetadata(string key)
    {
        _metadata.Remove(key);
    }

    public T? GetMetadata<T>(string key)
    {
        return _metadata.TryGetValue(key, out var value) ? (T?)value : default;
    }

    public abstract AbilityContainer GetAbilities();
}
