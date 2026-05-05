using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using TianShiTools.AssetBundle.Vfs;
using TianShiTools.Database.Api.Endfield;

namespace TianShiTools.Database.Api;

public class TableManager(VfsDirectory vfs)
{
    private IServiceProvider? _serviceProvider;

    public GenericTableFactory GenericFactory => _serviceProvider!.GetRequiredService<GenericTableFactory>();
    
    public void Initialize()
    {
        if (_serviceProvider is not null)
        {
            _serviceProvider = null;
            GC.Collect();
        }
        
        IServiceCollection services = new ServiceCollection();
        
        services.AddDataTables();
        services.AddSingleton(vfs);
        services.AddMemoryCache();
        
        _serviceProvider = services.BuildServiceProvider();
    }

    public IEnumerable<T> ResolveTable<T>()
    {
        return _serviceProvider!.GetServices<T>();
    }
    
    public I18NTableList I18nTables => _serviceProvider!.GetRequiredService<I18NTableList>();
    
    public IEnumerable<string> TableNames => GenericFactory.AllTableNames;

    public IEnumerable<object> GetTableValues(string tableName)
    {
        if (GenericFactory.TryGetValue(tableName, out var generic)) return generic.Values;
        throw new FileNotFoundException();
    }
    
    public GenericTable GetGenericTable(string tableName)
        => GenericFactory.TryGetGenericValue(tableName, out var generic) ? generic : throw new ArgumentOutOfRangeException(nameof(tableName));
    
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

    public Dictionary<string, object> GetTableAllData(string tableName)
    {
        var table = GenericFactory.TryGetValue(tableName, out var generic) 
            ? generic
            : throw new FileNotFoundException();

        return table.Keys.Zip(table.Values)
            .ToDictionary(k => k.First,  v => v.Second);
    }
}
