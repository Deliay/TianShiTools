using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database;

public interface IDataTableInFile
{
    public IEnumerable<string> Keys { get; }
    public IEnumerable<object> Values { get; }
    public object? GetTableValue(string key);
    public bool ContainsKey(string key);
    public bool TryGetTableValue(string key, out object? value);
}

public interface IDataTableInFile<TSelf> : IDataTableInFile where TSelf : IDataTableInFile<TSelf>
{
    public static abstract ValueTask<TSelf> LoadFromTableCfgFolder(string dir,
        CancellationToken cancellationToken = default);


    public static abstract ValueTask<TSelf>
        LoadFromStream(Stream stream, CancellationToken cancellationToken = default);


    public static abstract TSelf LoadFromString(string json);
}
