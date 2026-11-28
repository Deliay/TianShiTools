using System.Collections;
using System.Text.RegularExpressions;

namespace TianShiTools.AssetBundle.Vfs;

public class FileTree : IEnumerable<string>
{
    public IEnumerator<string> GetEnumerator() => _files.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _files.GetEnumerator();

    private readonly Dictionary<string, HashSet<string>> _treeFolder = new(StringComparer.Ordinal)
    {
        { Root, new HashSet<string>(StringComparer.Ordinal) },
    };

    private readonly Dictionary<string, HashSet<string>> _treeFiles = new(StringComparer.Ordinal);
    private readonly List<string> _files = [];

    public const string Root = "";

    public void AddRange(IEnumerable<string> paths)
    {
        if (paths is ICollection<string> col)
            _files.EnsureCapacity(_files.Count + col.Count);

        foreach (var path in paths)
        {
            Add(path);
        }
    }

    public void Add(string path)
    {
        _files.Add(path);

        var dirSpan = Path.GetDirectoryName(path.AsSpan());
        var filesLookup = _treeFiles.GetAlternateLookup<ReadOnlySpan<char>>();
        if (filesLookup.TryGetValue(dirSpan, out var files))
        {
            files.Add(path);
            return;
        }

        var dir = dirSpan.IsEmpty ? Root : dirSpan.ToString();
        files = new HashSet<string>(StringComparer.Ordinal) { path };
        _treeFiles.Add(dir, files);

        var folder = dir;
        var parentSpan = Path.GetDirectoryName(folder.AsSpan());
        var folderLookup = _treeFolder.GetAlternateLookup<ReadOnlySpan<char>>();

        while (!parentSpan.IsEmpty)
        {
            if (folderLookup.TryGetValue(parentSpan, out var parentDirs))
            {
                parentDirs.Add(folder);
                return;
            }

            var parent = parentSpan.ToString();
            parentDirs = new HashSet<string>(StringComparer.Ordinal) { folder };
            _treeFolder.Add(parent, parentDirs);

            folder = parent;
            parentSpan = Path.GetDirectoryName(folder.AsSpan());
        }

        _treeFolder[Root].Add(folder);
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
        foreach (var f in _files)
        {
            if (suffix is not null && !f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                continue;
            if (regex.IsMatch(f))
                yield return f;
        }
    }
}
