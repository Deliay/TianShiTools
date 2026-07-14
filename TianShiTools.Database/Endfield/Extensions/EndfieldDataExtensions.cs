using System.Data;
using System.Reflection;
using AwaitableObject;
using Microsoft.Extensions.DependencyInjection;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Extensions;

public static class EndfieldDataExtensions
{
    private static readonly HashSet<Type> RegisteredTypes = [];
    extension(IServiceCollection services)
    {
        public async ValueTask AddEndfieldDataTableByRequirements(string tableCfgDir, Assembly[] assemblies,
            CancellationToken cancellationToken = default)
        {
            var tableTypes = assemblies.SelectMany(SearchAssemblyDataTableRequirements).Distinct();

            foreach (var tableType in tableTypes)
            {
                if (RegisteredTypes.Contains(tableType)) continue;
                if (tableType.ContainsGenericParameters) continue;
                await services.AddTableLoadAsync(tableType, tableCfgDir, cancellationToken);
                RegisteredTypes.Add(tableType);
            }
        }

        public async ValueTask AddEndfieldI18N<TLocale>(string tableCfgDir, CancellationToken cancellationToken = default)
            where TLocale : class, ILocale
        {
            if (RegisteredTypes.Contains(typeof(I18N<TLocale>))) return;
            
            var instance = await I18N<TLocale>.LoadFromTableCfgFolder(tableCfgDir, cancellationToken);
            services.AddSingleton(instance);
            RegisteredTypes.Add(typeof(I18N<TLocale>));

            if (services.Any(p => p.ServiceType == typeof(I18N))) return;
            services.AddSingleton<I18N>(sp => sp.GetRequiredService<I18N<TLocale>>());
        }

        public async ValueTask AddDataTable<T>(string tableCfgDir, CancellationToken cancellationToken = default)
            where T : class, IDataTableInFile<T>
        {
            if (RegisteredTypes.Contains(typeof(T))) return;
            services.AddSingleton(await T.LoadFromTableCfgFolder(tableCfgDir, cancellationToken));
            RegisteredTypes.Add(typeof(T));
        }

        public async ValueTask AddAllDataTable(string tableCfgDir, CancellationToken cancellationToken = default)
        {
            foreach (var dataTableType in GetAllDataTableTypes())
            {
                await services.AddTableLoadAsync(dataTableType, tableCfgDir, cancellationToken);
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
            var targetType = type.BaseType ?? throw new ArgumentException("Invalid DataTable type", nameof(type));

            var methodInfo = targetType.GetMethod(nameof(IDataTableInFile<>.LoadFromTableCfgFolder))!;
            var ret = methodInfo.Invoke(null, [tableCfgDir, cancellationToken])!;
            return await AwaitableWrapper.Wrap(ret);
        }
        
        public async ValueTask<object> LoadDataTable(Stream stream, CancellationToken cancellationToken = default)
        {
            var targetType = type.BaseType ?? throw new ArgumentException("Invalid DataTable type", nameof(type));

            var methodInfo = targetType.GetMethod(nameof(IDataTableInFile<>.LoadFromStream))!;
            var ret = methodInfo.Invoke(null, [stream, cancellationToken])!;
            return await AwaitableWrapper.Wrap(ret);
        }
        
        public object LoadDataTableFromString(string json)
        {
            var targetType = type.BaseType ?? throw new ArgumentException("Invalid DataTable type", nameof(type));

            var methodInfo =
                type.GetMethod(nameof(IDataTableInFile<>.LoadFromString)) ??
                targetType.GetMethod(nameof(IDataTableInFile<>.LoadFromString)) ??
                type.GetMethod(nameof(I18N.LoadFromStream))!;
            return methodInfo.Invoke(null, [json])!;
        }
    }

}
