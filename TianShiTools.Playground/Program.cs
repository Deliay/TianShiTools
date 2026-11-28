using TianShiTools.AssetBundle.Unity;

var path = "/mnt/tmp/EndfieldDump4Tmp/icon_wpngem_01.png";
using var stream = File.OpenRead(path);
using var bundle = UnityBundle.Open(stream, "initial/1.ab");

foreach (var texture in bundle.EnumerateTextures())
{
    var target = Path.GetFileName(texture.StreamData.Path);
    Console.WriteLine($"{texture.Name} ({texture.Width}x{texture.Height}, {texture.TextureFormat}) -> {target}");
}

Console.WriteLine("Done");
