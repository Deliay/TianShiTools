using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api.Endfield;

namespace TianShiTools.Database.Api;

public class TableManager(VfsDirectory vfs) : IDisposable
{
    private ServiceProvider? _serviceProvider;
    private GenericTableFactory? _genericFactory;
    private I18NTableList? _i18nTables;

    public GenericTableFactory GenericFactory => _genericFactory!;
    
    public void Initialize()
    {
        var oldProvider = _serviceProvider;

        IServiceCollection services = new ServiceCollection();
        
        services.AddDataTables();
        services.AddI18NTables(vfs);
        services.AddSingleton(vfs);
        services.AddMemoryCache();
        
        var newProvider = services.BuildServiceProvider();
        _genericFactory = newProvider.GetRequiredService<GenericTableFactory>();
        _i18nTables = newProvider.GetRequiredService<I18NTableList>();
        _serviceProvider = newProvider;

        oldProvider?.Dispose();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var oldProvider = _serviceProvider;
        var i18nTables = await vfs.InitializeAllLanguageTableAsync(cancellationToken);

        IServiceCollection services = new ServiceCollection();

        services.AddDataTables();
        services.AddI18NTables(i18nTables);
        services.AddSingleton(vfs);
        services.AddMemoryCache();

        var newProvider = services.BuildServiceProvider();
        _genericFactory = newProvider.GetRequiredService<GenericTableFactory>();
        _i18nTables = newProvider.GetRequiredService<I18NTableList>();
        _serviceProvider = newProvider;

        oldProvider?.Dispose();
    }

    public IEnumerable<T> ResolveTable<T>()
    {
        return _serviceProvider!.GetServices<T>();
    }
    
    public I18NTableList I18nTables => _i18nTables!;
    
    public IEnumerable<string> TableNames => GenericFactory.AllTableNames;

    public IEnumerable<object> GetTableValues(string tableName)
    {
        if (GenericFactory.TryGetValue(tableName, out var generic)) return generic.Values;
        throw new FileNotFoundException();
    }
    
    public GenericTable GetGenericTable(string tableName)
        => GenericFactory.TryGetGenericValue(tableName, out var generic) ? generic : throw new ArgumentOutOfRangeException(nameof(tableName));

    public bool TryGetGenericTable(string tableName, [NotNullWhen(true)] out GenericTable? table)
        => GenericFactory.TryGetGenericValue(tableName, out table);

    public ValueTask<GenericTable?> TryGetGenericTableAsync(string tableName, CancellationToken cancellationToken = default)
        => GenericFactory.TryGetGenericValueAsync(tableName, cancellationToken);
    
    public IEnumerable<string> GetTableKeys(string tableName)
    {
        if (GenericFactory.TryGetValue(tableName, out var generic)) return generic.Keys;
        return [];
    }

    public bool HasTable(string tableName)
    {
        return GenericFactory.ContainsKey(tableName);
    }

    public object? GetTableValue(string tableName, string key)
    {
        if (GenericFactory.TryGetValue(tableName, out var generic)) return generic.GetTableValue(key);
        return null;
    }

    public IReadOnlyDictionary<string, JsonElement> GetTableAllData(string tableName)
    {
        return GenericFactory.TryGetGenericValue(tableName, out var generic)
            ? generic
            : throw new FileNotFoundException();
    }

    public void Dispose()
    {
        _serviceProvider?.Dispose();
        _serviceProvider = null;
    }
}
