using System.Diagnostics.CodeAnalysis;

namespace TianShiTools.Database.Api.Endfield.Resources;

public class VfsManager
{
    private Dictionary<string, VfsDirectory> vfsDirectories = [];
    
    public IEnumerable<string> Directories => vfsDirectories.Keys;

    public bool TryGetValue(string directory, [NotNullWhen(true)] out VfsDirectory? vfsDirectory)
    {
        return vfsDirectories.TryGetValue(directory, out vfsDirectory);
    }
    
    public async ValueTask LoadDirectory(string path, CancellationToken cancellationToken = default)
    {
        var dir = await VfsDirectory.LoadAsync(path, cancellationToken);
        vfsDirectories.Add(Path.GetFileName(path), dir);
    }
    
    public static async ValueTask<VfsManager> CreateAsync(CancellationToken cancellationToken = default, string? path = null)
    {
        path ??= Environment.GetEnvironmentVariable("ENDFIELD_DATA_PATH") ??
                 throw new ArgumentException("ENDFIELD_DATA_PATH is not set");
        
        var manager = new VfsManager();
        
        await manager.LoadDirectory(Path.Combine(path, "Persistent"), cancellationToken);
        await manager.LoadDirectory(Path.Combine(path, "StreamingAssets"), cancellationToken);

        return manager;
    }
}
