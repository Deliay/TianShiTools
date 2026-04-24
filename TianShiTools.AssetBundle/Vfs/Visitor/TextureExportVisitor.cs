using AnimeStudio;
using SixLabors.ImageSharp;

namespace TianShiTools.AssetBundle.Vfs.Visitor;

public class TextureExportVisitor(Predicate<Texture2D> predicate) : VfsAssetBundleVisitor
{
    private readonly Dictionary<string, List<Texture2D>> _exportList = [];
    private readonly List<MemoryStream> _exported = [];
    
    public override void OnResourceFile(FileReader file)
    {
        if (!_exportList.TryGetValue(file.FileName, out var textures)) return;

        Manager.resourceFileReaders.Add(file.FileName, file);
        try
        {
            foreach (var texture in textures)
            {
                var ms = new MemoryStream();
                try
                {
                    var image = texture.ConvertToImage(true);
                    image.SaveAsWebp(ms);
                    _exported.Add(ms);
                }
                catch
                {
                    ms.Dispose();
                }
            }
        }
        finally
        {
            Manager.resourceFileReaders.Remove(file.FileName);
        }
    }

    public override void OnSerializedFile(SerializedFile file)
    {
        foreach (var texture in file.m_Objects
                     .Where(obj => obj.classID == (int)ClassIDType.Texture2D)
                     .Select(obj => new ObjectReader(file.reader, file, obj, Manager.Game))
                     .Select(obj => new Texture2D(obj))
                     .Where(tex => predicate(tex)))
        {
            var target = Path.GetFileName(texture.m_StreamData.path);
            if (!_exportList.TryGetValue(target, out var textures)) _exportList.Add(target, textures = []);
            textures.Add(texture);
        }
    }

    public IEnumerable<Stream> LoadTextures(FileReader reader)
    {
        base.Load(reader);
        return _exported;
    }
}
