using AnimeStudio;

namespace TianShiTools.AssetBundle.Vfs.Visitor;

public abstract class VfsAssetBundleVisitor
{
    public readonly AssetsManager Manager = new()
    {
        Game = new Game(GameType.ArknightsEndfield, ""),
        Silent = true,
        ResolveDependencies = false,
    };

    public virtual void OnSerializedFile(SerializedFile file)
    {
        
    }

    public virtual void OnBundle(StreamFile file)
    {
        
    }

    public virtual void OnResourceFile(FileReader file)
    {
        
    }

    private SerializedFile ReadSerializedFile(FileReader reader)
    {
        return reader.FileType == FileType.AssetsFile 
            ? new SerializedFile(reader, Manager) 
            : throw new InvalidDataException("Invalid file type");
    }
    
    public void Load(FileReader reader)
    {
        if (reader.FileType == FileType.AssetsFile)
        {
            OnSerializedFile(ReadSerializedFile(reader));
        }
        else if (reader.FileType == FileType.VFSFile)
        {
            var vfs = new VFSFile(reader, "", GameType.ArknightsEndfield);
        
            foreach (var streamFile in vfs.fileList)
            {
                OnBundle(streamFile);
                using var inner = new FileReader(streamFile.fileName, streamFile.stream);
                Load(inner);
            }
        }
        else if (reader.FileType == FileType.ResourceFile)
        {
            OnResourceFile(reader);
        }
    }
}