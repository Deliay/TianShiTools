using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;

namespace TianShiTools.AssetBundle.Vfs;

public class VfsBlock
{
    private VfsBlock() {}

    private VFBlockMainInfo _blockMainInfo = null!;

    public VFBlockMainInfo Info => _blockMainInfo;
    
    private IReadOnlyDictionary<string, FVFBlockFileInfo> _files = null!;
    
    public string Dir { get; private set; }

    public static bool TryLoad(string path, [NotNullWhen(true)]out VfsBlock? vfsBlock)
    {
        var evfsCrc = Path.GetFileName(path);
        var blcFilePath = Path.Combine(path, $"{evfsCrc}.blc");
        if (!File.Exists(blcFilePath))
        {
            vfsBlock = null;
            return false;
        }

        var innerBlock = VfsReader.DecryptBlc(blcFilePath, VFSDefine.DefaultChaChaKey);
        var block = new VfsBlock
        {
            Dir = path,
            _blockMainInfo = innerBlock,
            _files = innerBlock.allChunks.SelectMany((c) => c.files)
                .ToDictionary(k => k.fileName, v => v),
        };

        vfsBlock = block;
        return true;
    }

    public IEnumerable<string> Files => _files.Keys;
    
    public bool TryGetFile(string fullPath, out FVFBlockFileInfo file)
        =>  _files.TryGetValue(fullPath, out file);

    public bool TryGetFile(Predicate<string> fullPath, out FVFBlockFileInfo file)
    {
        var filePair = _files.FirstOrDefault((pair) => fullPath(pair.Key));
        if (filePair.Key is null)
        {
            file = default;
            return false;
        }
        
        file = filePair.Value;
        return true;
    }
}
