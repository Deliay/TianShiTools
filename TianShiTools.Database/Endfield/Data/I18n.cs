using System.Text.Json;
using TianShiTools.Database.Endfield.Gameplay;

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
    public string ToString<T>(I18N<T> dict) where T : ILocale
    {
        return dict[id];
    }
    
    public AttributeSource ToSource(string? remark = null) => new(this, remark);
}

public class I18N : Dictionary<long, string>
{
    public static async ValueTask<I18N> LoadFromTableCfgFolder(string dir, KnownLanguages language,
        CancellationToken cancellationToken = default)
    {
        var path = Path.Join(dir, $"I18nTextTable_{language}.json");
        
        if (!File.Exists(path)) throw new FileNotFoundException(path);

        await using var readStream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<I18N>(readStream, cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException($"{path} includes invalid content!");
    }

    public string this[I18nRef index] => this[index.id];
}

public class I18N<T> : I18N, IDataTableInFile<I18N<T>> where T : ILocale
{
    public static async ValueTask<I18N<T>> LoadFromTableCfgFolder(string dir, CancellationToken cancellationToken = default)
    {
        var path = Path.Join(dir, $"I18nTextTable_{T.Locale}.json");
        
        if (!File.Exists(path)) throw new FileNotFoundException(path);

        await using var readStream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<I18N<T>>(readStream, cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException($"{path} includes invalid content!");
    }
    
}
