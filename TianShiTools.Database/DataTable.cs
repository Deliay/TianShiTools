using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace TianShiTools.Database;

public class DataTable<TSelf, TData>
    : IReadOnlyDictionary<string, TData>, IDictionary<string, TData>, IDataTableInFile<TSelf>
    where TSelf : DataTable<TSelf, TData>
{
    private readonly Dictionary<string, TData> _dictionaryImplementation = new(StringComparer.Ordinal);

    public static async ValueTask<TSelf> LoadFromTableCfgFolder(string dir, CancellationToken cancellationToken = default)
    {
        var path = Path.Join(dir, $"{typeof(TSelf).Name}.json");
        
        if (!File.Exists(path)) throw new FileNotFoundException(path);

        await using var readStream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);

        return await LoadFromStream(readStream, cancellationToken);
    }

    public static async ValueTask<TSelf> LoadFromStream(Stream stream, CancellationToken cancellationToken = default)
    {
        return await JsonSerializer.DeserializeAsync<TSelf>(
                   stream,
                   cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException($"stream includes invalid content!");
    }

    public static TSelf LoadFromString(string json)
    {
        return JsonSerializer.Deserialize<TSelf>(json)
               ?? throw new InvalidOperationException($"stream includes invalid content!");
    }

    public static TSelf LoadFromUtf8(ReadOnlySpan<byte> utf8Json)
    {
        return JsonSerializer.Deserialize<TSelf>(utf8Json)
               ?? throw new InvalidOperationException($"stream includes invalid content!");
    }

    public TData this[int index]
    {
        get
        {
            Span<char> buffer = stackalloc char[16];
            index.TryFormat(buffer, out var written);
            return _dictionaryImplementation.GetAlternateLookup<ReadOnlySpan<char>>()[buffer[..written]];
        }
    }

    public TData this[long index]
    {
        get
        {
            Span<char> buffer = stackalloc char[24];
            index.TryFormat(buffer, out var written);
            return _dictionaryImplementation.GetAlternateLookup<ReadOnlySpan<char>>()[buffer[..written]];
        }
    }

    public Dictionary<string, TData>.Enumerator GetEnumerator() => _dictionaryImplementation.GetEnumerator();

    IEnumerator<KeyValuePair<string, TData>> IEnumerable<KeyValuePair<string, TData>>.GetEnumerator()
    {
        return _dictionaryImplementation.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_dictionaryImplementation).GetEnumerator();
    }

    void ICollection<KeyValuePair<string, TData>>.Add(KeyValuePair<string, TData> item)
    {
        ((ICollection<KeyValuePair<string, TData>>)_dictionaryImplementation).Add(item);
    }

    void ICollection<KeyValuePair<string, TData>>.Clear()
    {
        _dictionaryImplementation.Clear();
    }

    bool ICollection<KeyValuePair<string, TData>>.Contains(KeyValuePair<string, TData> item)
    {
        return ((ICollection<KeyValuePair<string, TData>>)_dictionaryImplementation).Contains(item);
    }

    void ICollection<KeyValuePair<string, TData>>.CopyTo(KeyValuePair<string, TData>[] array, int arrayIndex)
    {
        ((ICollection<KeyValuePair<string, TData>>)_dictionaryImplementation).CopyTo(array, arrayIndex);
    }

    bool ICollection<KeyValuePair<string, TData>>.Remove(KeyValuePair<string, TData> item)
    {
        return ((ICollection<KeyValuePair<string, TData>>)_dictionaryImplementation).Remove(item);
    }

    int ICollection<KeyValuePair<string, TData>>.Count => _dictionaryImplementation.Count;

    bool ICollection<KeyValuePair<string, TData>>.IsReadOnly => ((ICollection<KeyValuePair<string, TData>>)_dictionaryImplementation).IsReadOnly;

    void IDictionary<string, TData>.Add(string key, TData value)
    {
        _dictionaryImplementation.Add(key, value);
    }

    IEnumerable<object> IDataTableInFile.Values => Values.Cast<object>();

    public object? GetTableValue(string key)
    {
        return _dictionaryImplementation.TryGetValue(key, out var value) ? value : null;
    }

    bool IDictionary<string, TData>.ContainsKey(string key)
    {
        return _dictionaryImplementation.ContainsKey(key);
    }

    public bool TryGetTableValue(string key, out object? value)
    {
        var result = TryGetValue(key, out var data);
        value = data;
        return result;
    }

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out TData value)
    {
        return _dictionaryImplementation.TryGetValue(key, out value);
    }

    public TData this[string key] => _dictionaryImplementation[key];

    public IEnumerable<string> Keys => _dictionaryImplementation.Keys;

    public IEnumerable<TData> Values => _dictionaryImplementation.Values;

    bool IDictionary<string, TData>.Remove(string key)
    {
        return _dictionaryImplementation.Remove(key);
    }

    public bool ContainsKey(string key)
    {
        return _dictionaryImplementation.ContainsKey(key);
    }

    bool IDictionary<string, TData>.TryGetValue(string key, [MaybeNullWhen(false)] out TData value)
    {
        return _dictionaryImplementation.TryGetValue(key, out value);
    }

    TData IDictionary<string, TData>.this[string key]
    {
        get => _dictionaryImplementation[key];
        set => _dictionaryImplementation[key] = value;
    }

    ICollection<string> IDictionary<string, TData>.Keys => _dictionaryImplementation.Keys;

    ICollection<TData> IDictionary<string, TData>.Values => _dictionaryImplementation.Values;
    public int Count => _dictionaryImplementation.Count;
}
