using System.Collections.Concurrent;
using System.Reflection;
using AwaitableObject;
using Microsoft.Extensions.DependencyInjection;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Extensions;

public static class EndfieldDataExtensions
{
    private static readonly ConcurrentDictionary<Type, byte> RegisteredTypes = new();
    private static readonly ConcurrentDictionary<Type, MethodInfo> LoadFolderMethodCache = new();
    private static readonly ConcurrentDictionary<Type, MethodInfo> LoadStreamMethodCache = new();
    private static readonly ConcurrentDictionary<Type, MethodInfo> LoadStringMethodCache = new();

    extension(IServiceCollection services)
    {
        public async ValueTask AddEndfieldDataTableByRequirements(string tableCfgDir, Assembly[] assemblies,
            CancellationToken cancellationToken = default)
        {
            var tableTypes = assemblies.SelectMany(SearchAssemblyDataTableRequirements).Distinct();

            foreach (var tableType in tableTypes)
            {
                if (tableType.ContainsGenericParameters) continue;
                if (!RegisteredTypes.TryAdd(tableType, 0)) continue;
                await services.AddTableLoadAsync(tableType, tableCfgDir, cancellationToken);
            }
        }

        public async ValueTask AddEndfieldI18N<TLocale>(string tableCfgDir, CancellationToken cancellationToken = default)
            where TLocale : class, ILocale
        {
            if (!RegisteredTypes.TryAdd(typeof(I18N<TLocale>), 0)) return;
            
            var instance = await I18N<TLocale>.LoadFromTableCfgFolder(tableCfgDir, cancellationToken);
            services.AddSingleton(instance);

            if (services.Any(p => p.ServiceType == typeof(I18N))) return;
            services.AddSingleton<I18N>(sp => sp.GetRequiredService<I18N<TLocale>>());
        }

        public async ValueTask AddDataTable<T>(string tableCfgDir, CancellationToken cancellationToken = default)
            where T : class, IDataTableInFile<T>
        {
            if (!RegisteredTypes.TryAdd(typeof(T), 0)) return;
            services.AddSingleton(await T.LoadFromTableCfgFolder(tableCfgDir, cancellationToken));
        }

        public async ValueTask AddAllDataTable(string tableCfgDir, CancellationToken cancellationToken = default)
        {
            var loaded = new ConcurrentBag<(Type Type, object Instance)>();
            await Parallel.ForEachAsync(GetAllDataTableTypes(), cancellationToken, async (dataTableType, ct) =>
            {
                var instance = await dataTableType.LoadDataTable(tableCfgDir, ct);
                loaded.Add((dataTableType, instance));
            });

            foreach (var (type, instance) in loaded)
            {
                services.AddSingleton(type, instance);
                services.AddSingleton(typeof(IDataTableInFile), instance);
            }
        }
        
        private async ValueTask AddTableLoadAsync(Type type, string tableCfgDir,
            CancellationToken cancellationToken = default)
        {
            var instance = await type.LoadDataTable(tableCfgDir, cancellationToken);
            services.AddSingleton(type, instance);
            services.AddSingleton(typeof(IDataTableInFile), instance);
        }
    }

    private const BindingFlags DefaultFlags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    extension(Assembly assembly)
    {
        private IEnumerable<Type> SearchAssemblyDataTableRequirements()
        {
            return assembly.GetTypes()
                .SelectMany(t => t.GetProperties(DefaultFlags).Select(p => p.PropertyType)
                    .Concat(t.GetConstructors(DefaultFlags).SelectMany(c => c.GetParameters().Select(p => p.ParameterType)))
                    .Concat(t.GetFields(DefaultFlags).Select(f => f.FieldType)))
                .Where(t => t.IsAssignableTo(typeof(IDataTableInFile)))
                .Distinct();
        }
    }

    
    public static HashSet<Type> GetAllDataTableTypes()
    {
        return typeof(IDataTableInFile).Assembly.GetTypes()
            .Where(t => t.IsAssignableTo(typeof(IDataTableInFile)))
            .Where(t => t is { IsInterface: false, ContainsGenericParameters: false })
            .ToHashSet();
    }
    
    extension(Type type)
    {
        public async ValueTask<object> LoadDataTable(string tableCfgDir,
            CancellationToken cancellationToken = default)
        {
            var methodInfo = LoadFolderMethodCache.GetOrAdd(type, static t =>
            {
                var targetType = t.BaseType ?? throw new ArgumentException("Invalid DataTable type", nameof(t));
                return targetType.GetMethod(nameof(IDataTableInFile<>.LoadFromTableCfgFolder))!;
            });
            var ret = methodInfo.Invoke(null, [tableCfgDir, cancellationToken])!;
            return await AwaitableWrapper.Wrap(ret);
        }
        
        public async ValueTask<object> LoadDataTable(Stream stream, CancellationToken cancellationToken = default)
        {
            var methodInfo = LoadStreamMethodCache.GetOrAdd(type, static t =>
            {
                var targetType = t.BaseType ?? throw new ArgumentException("Invalid DataTable type", nameof(t));
                return targetType.GetMethod(nameof(IDataTableInFile<>.LoadFromStream))!;
            });
            var ret = methodInfo.Invoke(null, [stream, cancellationToken])!;
            return await AwaitableWrapper.Wrap(ret);
        }
        
        public object LoadDataTableFromString(string json)
        {
            var methodInfo = LoadStringMethodCache.GetOrAdd(type, static t =>
            {
                var targetType = t.BaseType ?? throw new ArgumentException("Invalid DataTable type", nameof(t));
                return t.GetMethod(nameof(IDataTableInFile<>.LoadFromString)) ??
                       targetType.GetMethod(nameof(IDataTableInFile<>.LoadFromString)) ??
                       t.GetMethod(nameof(I18N.LoadFromStream))!;
            });
            return methodInfo.Invoke(null, [json])!;
        }
    }

}
