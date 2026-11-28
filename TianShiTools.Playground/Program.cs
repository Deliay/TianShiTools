using TianShiTools.AssetBundle.Unity;
using TianShiTools.AssetBundle.Vfs.Visitor;

var path = "/mnt/tmp/EndfieldDump4Tmp/icon_wpngem_01.png";
using var stream = File.OpenRead(path);

var test = new TestVisitor();
test.Load(stream, "initial/1.ab");

Console.WriteLine("Done");

class TestVisitor : VfsAssetBundleVisitor
{
    public override void OnSerializedFile(SerializedFile file)
    {
        foreach (var obj in file.Objects)
        {
            if (obj.ClassId != (int)ClassIDType.Texture2D)
                continue;

            var texture = new Texture2D(file, obj);
            var target = Path.GetFileName(texture.StreamData.Path);
            Console.WriteLine($"{texture.Name} ({texture.Width}x{texture.Height}, {texture.TextureFormat}) -> {target}");
        }
    }
}
