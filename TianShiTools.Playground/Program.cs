using AnimeStudio;
using SixLabors.ImageSharp;
using TianShiTools.AssetBundle.Vfs.Visitor;

var path = "/mnt/tmp/EndfieldDump4Tmp/icon_wpngem_01.png";
using var stream = File.OpenRead(path);
using var reader = new FileReader("initial/1.ab", stream);

var test = new TestVisitor();

test.Load(reader);

Console.WriteLine("Done");

class TestVisitor : VfsAssetBundleVisitor
{
    private Dictionary<string, List<Texture2D>> textures = [];
    
    public override void OnSerializedFile(SerializedFile file)
    {
        foreach (var texture in from obj in file.m_Objects 
                 select new ObjectReader(file.reader, file, obj, Manager.Game) 
                 into objReader where objReader.type == ClassIDType.Texture2D 
                 select new Texture2D(objReader))
        {
            var target = Path.GetFileName(texture.m_StreamData.path);
            file.assetsManager.resourceFileReaders.Add(target, file.reader);
            
            Console.WriteLine(target);
            file.assetsManager.resourceFileReaders.Remove(target);
        }
    }
}