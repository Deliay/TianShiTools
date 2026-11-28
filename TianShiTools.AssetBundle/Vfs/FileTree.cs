using System.Collections;
using System.Text.RegularExpressions;

namespace TianShiTools.AssetBundle.Vfs;

public class FileTree : IEnumerable<string>
{
    public IEnumerator<string> GetEnumerator() => _files.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _files.GetEnumerator();
    
    private readonly SortedDictionary<string, HashSet<string>> _treeFolder = new()
    {
        { Root, [] },
    };

    private readonly SortedDictionary<string, HashSet<string>> _treeFiles = [];
    private readonly List<string> _files = [];

    public const string Root = "";

    public void AddRange(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            Add(path);
        }
    }
    
    public void Add(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? Root;
        if (!_treeFiles.TryGetValue(dir, out var files)) _treeFiles.Add(dir, files = []);
        files.Add(path);
        _files.Add(path);

        var folder = dir;
        var parent = Path.GetDirectoryName(dir) ?? string.Empty;
        while (parent != string.Empty)
        {
            if (!_treeFolder.TryGetValue(parent, out var parentDirs)) _treeFolder.Add(parent, parentDirs = []);
            parentDirs.Add(folder);

            folder = parent;
            parent = Path.GetDirectoryName(parent) ?? string.Empty;
        }

        _treeFolder[string.Empty].Add(folder);
    }

    public IEnumerable<string> GetFolders(string path = Root)
    {
        return _treeFolder.TryGetValue(path, out var folders) ? folders : [];
    }

    public IEnumerable<string> GetFiles(string path = Root)
    {
        return _treeFiles.TryGetValue(path, out var files) ? files : [];
    }

    public IEnumerable<string> SearchFiles(Regex regex, string? suffix)
    {
        return _files.Where(f =>
            regex.IsMatch(f) && (suffix is null || f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)));
    }
}