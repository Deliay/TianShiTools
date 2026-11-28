using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TianShiTools.Database.Endfield.Data;

public interface ILocale
{
    public static abstract string Locale { get; } 
}

public enum KnownLanguages
{
    CN,
    EN,
    JP,
}

public static class Languages
{
    public abstract class Chinese : ILocale
    {
        public static string Locale => "CN";
    }
    public abstract class English : ILocale
    {
        public static string Locale => "EN";
    }
    public abstract class Japanese : ILocale
    {
        public static string Locale => "JP";
    }
}

public readonly record struct I18nRef(long id, string text)
{
    public static I18nRef Empty => new(0, string.Empty);
    
    [JsonIgnore]
    public bool IsEmpty => id == 0;

    public string ToString<T>(I18N<T> dict) where T : ILocale
    {
        return dict[id];
    }
}

public interface II18N : IDataTableInFile
{
    public string Locale { get; }
    
    public bool TryGetValue(long id, [NotNullWhen(true)]out string? value);
}

public class I18N : Dictionary<long, string>, II18N
{
    private static readonly ConcurrentDictionary<KnownLanguages, I18N> LoadedI18N = new();
    
    public virtual string Locale { get; private set; } = string.Empty;
    
    public static async ValueTask<I18N> LoadFromTableCfgFolder(string dir, KnownLanguages language,
        CancellationToken cancellationToken = default)
    {
        if (LoadedI18N.TryGetValue(language, out var instance)) return instance;
        var path = Path.Join(dir, $"I18nTextTable_{language}.json");
        
        if (!File.Exists(path)) throw new FileNotFoundException(path);

        await using var readStream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        instance = await JsonSerializer.DeserializeAsync<I18N>(readStream, cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException($"{path} includes invalid content!");
        instance.Locale = language.ToString();
        return LoadedI18N.GetOrAdd(language, instance);
    }

    private static string PathToLocale(string path) => Path.GetFileNameWithoutExtension(path.AsSpan())[^2..].ToString();

    public static async ValueTask<I18N> LoadFromStream(Stream stream, string path, CancellationToken cancellationToken = default)
    {
        var instance = await JsonSerializer.DeserializeAsync<I18N>(stream, cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException($"stream includes invalid content!");
        
        instance.Locale = PathToLocale(path);

        return instance;
    }

    public static I18N LoadFromString(string path, string json)
    {
        var instance = JsonSerializer.Deserialize<I18N>(json)
               ?? throw new InvalidOperationException($"stream includes invalid content!");
        
        instance.Locale = PathToLocale(path);
        
        return instance;
    }

    public static I18N LoadFromUtf8(string path, ReadOnlySpan<byte> utf8Json)
    {
        var instance = JsonSerializer.Deserialize<I18N>(utf8Json)
               ?? throw new InvalidOperationException($"stream includes invalid content!");

        instance.Locale = PathToLocale(path);

        return instance;
    }

    public string this[I18nRef index] => this[index.id];
    IEnumerable<string> IDataTableInFile.Keys => base.Keys.Select(k => k.ToString());
    IEnumerable<object> IDataTableInFile.Values => base.Values;
    public object? GetTableValue(string key) => long.TryParse(key, out var id) && TryGetValue(id, out var value) ? value : null;
    public bool ContainsKey(string key) => long.TryParse(key, out var id) && ContainsKey(id);

    public bool TryGetTableValue(string key, out object? value)
    {
        if (long.TryParse(key, out var id) && TryGetValue(id, out var rawValue))
        {
            value = rawValue;
            return true;
        }
        value = null;
        return false;
    }
}

public class I18N<T> : I18N, IDataTableInFile<I18N<T>> where T : ILocale
{
    public string TypeLocale => T.Locale;
    public override string Locale => T.Locale;
    
    public static async ValueTask<I18N<T>> LoadFromTableCfgFolder(string dir, CancellationToken cancellationToken = default)
    {
        var path = Path.Join(dir, $"I18nTextTable_{T.Locale}.json");
        
        if (!File.Exists(path)) throw new FileNotFoundException(path);

        await using var readStream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);

        return await LoadFromStream(readStream, cancellationToken);
    }

    public static async ValueTask<I18N<T>> LoadFromStream(Stream stream, CancellationToken cancellationToken = default)
    {
        return await JsonSerializer.DeserializeAsync<I18N<T>>(stream, cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException($"stream includes invalid content!");
    }

    public static I18N<T> LoadFromString(string json)
    {
        return JsonSerializer.Deserialize<I18N<T>>(json)
               ?? throw new InvalidOperationException($"stream includes invalid content!");
    }
}

public record I18nAnalysisResult(string Table, string Path, long Id);
