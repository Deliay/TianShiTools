namespace TianShiTools.Database;

public interface INetworkStorage
{
    ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);
    ValueTask<HashSet<string>> GetKeysAsync(string category, CancellationToken cancellationToken = default);
    ValueTask PutAsync<T>(string key, T value, CancellationToken cancellationToken = default);
    ValueTask<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default);
}
