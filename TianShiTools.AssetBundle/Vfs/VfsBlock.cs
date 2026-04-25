using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsBlock(ILogger<VfsBlock> logger)
{
    private VFBlockMainInfo _blockMainInfo = null!;

    public VFBlockMainInfo Info => _blockMainInfo;
    
    private IReadOnlyDictionary<string, FVFBlockFileInfo> _files = null!;
    
    public string Dir { get; private set; }

    public void Initialize(string path)
    {
        var evfsCrc = Path.GetFileName(path);
        var blcFilePath = Path.Combine(path, $"{evfsCrc}.blc");
        if (!File.Exists(blcFilePath)) throw new FileNotFoundException(blcFilePath);

        var innerBlock = VfsReader.DecryptBlc(blcFilePath, VFSDefine.DefaultChaChaKey);

        LogStartingReadFileListFromVfsBlockBlocktype(innerBlock.blockType);
        
        Dir = path;
        _blockMainInfo = innerBlock;
        _files = innerBlock.allChunks.SelectMany((c) => c.files)
            .ToDictionary(k => k.fileName, v => v);
        
        LogCountFilesInBlockBlocktypeWasIndexed(_files.Count, innerBlock.blockType);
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

    [LoggerMessage(LogLevel.Information, "Starting read file list from VFS block {blockType}")]
    partial void LogStartingReadFileListFromVfsBlockBlocktype(EVFSBlockType blockType);

    [LoggerMessage(LogLevel.Information, "{count} files in block:{blockType} was indexed.")]
    partial void LogCountFilesInBlockBlocktypeWasIndexed(int count, EVFSBlockType blockType);
}
