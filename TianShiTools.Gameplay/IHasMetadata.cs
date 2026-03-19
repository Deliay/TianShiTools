namespace TianShiTools.Gameplay;

public interface IHasMetadata
{
    public void AddMetadata<T>(string key, T? value);
    public void RemoveMetadata(string key);
    public T? GetMetadata<T>(string key);
}
