# EndfieldDataExtensions.cs Documentation

This file provides extension methods for `IServiceCollection` and `Assembly` to facilitate the registration and loading of data tables and internationalization (I18n) data within the Endfield project.

## Static Class: `EndfieldDataExtensions`

This class contains extension methods to integrate data loading and I18n into the service collection.

### Fields

| Field | Type | Description |
|---|---|---|
| `RegisteredTypes` | `HashSet<Type>` | A static `HashSet` to keep track of already registered types to prevent duplicate registrations. |
| `DefaultFlags` | `BindingFlags` | Default binding flags used for reflection to get members (properties, constructors, fields). |

### Extension Methods for `IServiceCollection`

#### `AddEndfieldDataTableByRequirements(this IServiceCollection services, string tableCfgDir, Assembly[] assemblies, CancellationToken cancellationToken = default)`
Asynchronously adds Endfield data tables to the service collection based on requirements found in the provided assemblies.

| Parameter | Type | Description |
|---|---|---|
| `services` | `IServiceCollection` | The service collection to extend. |
| `tableCfgDir` | `string` | The directory where table configuration files are located. |
| `assemblies` | `Assembly[]` | An array of assemblies to search for data table requirements. |
| `cancellationToken` | `CancellationToken` | A token to observe for cancellation requests. |

#### `AddEndfieldI18N<TLocale>(this IServiceCollection services, string tableCfgDir, CancellationToken cancellationToken = default)`
Asynchronously adds Endfield I18n services to the service collection for a specific locale.

| Parameter | Type | Description |
|---|---|---|
| `services` | `IServiceCollection` | The service collection to extend. |
| `tableCfgDir` | `string` | The directory where table configuration files are located. |
| `cancellationToken` | `CancellationToken` | A token to observe for cancellation requests. |
| `TLocale` | `class, ILocale` | The type representing the locale (e.g., `Languages.English`). |

#### `AddDataTable<T>(this IServiceCollection services, string tableCfgDir, CancellationToken cancellationToken = default)`
Asynchronously adds a generic data table to the service collection.

| Parameter | Type | Description |
|---|---|---|
| `services` | `IServiceCollection` | The service collection to extend. |
| `tableCfgDir` | `string` | The directory where table configuration files are located. |
| `cancellationToken` | `CancellationToken` | A token to observe for cancellation requests. |
| `T` | `class, IDataTableInFile<T>` | The type of the data table to add. |

#### `AddTableLoadAsync(this IServiceCollection services, Type type, string tableCfgDir, CancellationToken cancellationToken = default)`
Private asynchronous helper method to load and add a data table instance to the service collection.

| Parameter | Type | Description |
|---|---|---|
| `services` | `IServiceCollection` | The service collection. |
| `type` | `Type` | The type of the data table. |
| `tableCfgDir` | `string` | The directory where table configuration files are located. |
| `cancellationToken` | `CancellationToken` | A token to observe for cancellation requests. |

### Extension Methods for `Assembly`

#### `SearchAssemblyDataTableRequirements(this Assembly assembly)`
Private method to search an assembly for types that implement `IDataTableInFile` based on properties, constructor parameters, and fields.

| Parameter | Type | Description |
|---|---|---|
| `assembly` | `Assembly` | The assembly to search. |

### Private Static Methods

#### `GetAllDataTableTypes()`
Retrieves all types within the `IDataTableInFile`'s assembly that are assignable to `IDataTableInFile`.

#### `LoadDataTable(Type type, string tableCfgDir, CancellationToken cancellationToken = default)`
Asynchronously loads a data table instance given its type and configuration directory.

| Parameter | Type | Description |
|---|---|---|
| `type` | `Type` | The type of the data table to load. |
| `tableCfgDir` | `string` | The directory where table configuration files are located. |
| `cancellationToken` | `CancellationToken` | A token to observe for cancellation requests. |
