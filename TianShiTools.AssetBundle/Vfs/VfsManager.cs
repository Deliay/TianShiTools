using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsManager(ILogger<VfsManager> logger, IServiceProvider serviceProvider)
{
    private Dictionary<string, VfsDirectory> vfsDirectories = [];
    
    public IEnumerable<string> Directories => vfsDirectories.Keys;
    
    public IEnumerable<VfsDirectory> VfsDirectories => vfsDirectories.Values;

    public bool TryGetValue(string directory, [NotNullWhen(true)] out VfsDirectory? vfsDirectory)
    {
        return vfsDirectories.TryGetValue(directory, out vfsDirectory);
    }
    
    public void LoadDirectory(string path)
    {
        var dir = serviceProvider.GetRequiredService<VfsDirectory>();
        vfsDirectories.Add(Path.GetFileName(path), dir);
        dir.InitializeAsync(path);
    }
    
    public void Initialize(string? path = null)
    {
        path ??= Environment.GetEnvironmentVariable("ENDFIELD_DATA_PATH") ??
                 throw new ArgumentException("ENDFIELD_DATA_PATH is not set");
        
        LogInitializingAssetsFromFolderPath(path);
        LoadDirectory(Path.Combine(path, "Persistent"));
    }

    [LoggerMessage(LogLevel.Information, "Initializing assets from folder {path}")]
    partial void LogInitializingAssetsFromFolderPath(string path);
}
