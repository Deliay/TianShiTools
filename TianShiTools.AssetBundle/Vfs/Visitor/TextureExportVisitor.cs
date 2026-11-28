using TianShiTools.AssetBundle.Unity;

namespace TianShiTools.AssetBundle.Vfs.Visitor;

public class TextureExportVisitor(
    Predicate<Texture2D> predicate,
    TextureImageFormat imageFormat = TextureImageFormat.WebP) : VfsAssetBundleVisitor
{
    private readonly List<Texture2D> _matchedTextures = [];
    private readonly Dictionary<string, Stream> _resourceStreams = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<MemoryStream> _exported = [];

    public override void OnResourceFile(string fileName, Stream stream)
    {
        _resourceStreams[fileName] = stream;
    }

    public override void OnSerializedFile(SerializedFile file)
    {
        foreach (var obj in file.Objects)
        {
            if (obj.ClassId != (int)ClassIDType.Texture2D)
                continue;

            var texture = new Texture2D(file, obj);
            if (predicate(texture))
            {
                _matchedTextures.Add(texture);
            }
        }
    }

    protected override void OnLoadCompleted()
    {
        foreach (var texture in _matchedTextures)
        {
            try
            {
                _exported.Add(Texture2DConverter.ConvertToStream(texture, _resourceStreams, imageFormat, flip: true));
            }
            catch
            {
                // Skip undecodable textures, preserving previous visitor behavior
            }
        }
    }

    public IEnumerable<Stream> LoadTextures(Stream stream, string fileName = "")
    {
        Load(stream, fileName);
        return _exported;
    }
}
