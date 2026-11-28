using TianShiTools.AssetBundle.Unity;
using TianShiTools.AssetBundle.Unity.Endfield;

namespace TianShiTools.AssetBundle.Vfs.Visitor;

public readonly record struct BundleStreamFile(string FileName, Stream Stream);

public abstract class VfsAssetBundleVisitor
{
    public virtual void OnSerializedFile(SerializedFile file)
    {
    }

    public virtual void OnBundle(BundleStreamFile file)
    {
    }

    public virtual void OnResourceFile(string fileName, Stream stream)
    {
    }

    public void Load(Stream stream, string fileName = "")
    {
        var data = ReadAllBytes(stream);
        Load(data, fileName);
    }

    public void Load(byte[] data, string fileName = "")
    {
        if (EndfieldBundleFile.IsEndfieldBundle(data))
        {
            var bundle = EndfieldBundleFile.Parse(data);
            var openedStreams = new List<Stream>(bundle.Nodes.Count);
            try
            {
                foreach (var node in bundle.Nodes)
                {
                    var nodeStream = bundle.OpenNodeStream(node);
                    openedStreams.Add(nodeStream);
                    OnBundle(new BundleStreamFile(node.Path, nodeStream));

                    if (node.Path.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) ||
                        node.Path.EndsWith(".resource", StringComparison.OrdinalIgnoreCase))
                    {
                        OnResourceFile(Path.GetFileName(node.Path), nodeStream);
                        continue;
                    }

                    using var reader = new EndianBinaryReader(nodeStream, isBigEndian: true, leaveOpen: true);
                    if (SerializedFile.LooksLikeSerializedFile(reader, node.Path))
                    {
                        var serializedFile = new SerializedFile(reader, node.Path);
                        OnSerializedFile(serializedFile);
                    }
                    else
                    {
                        nodeStream.Position = 0;
                        OnResourceFile(Path.GetFileName(node.Path), nodeStream);
                    }
                }

                OnLoadCompleted();
            }
            finally
            {
                foreach (var s in openedStreams)
                {
                    s.Dispose();
                }
            }

            return;
        }

        using var ms = new MemoryStream(data, writable: false);
        using var singleReader = new EndianBinaryReader(ms, isBigEndian: true, leaveOpen: true);
        if (SerializedFile.LooksLikeSerializedFile(singleReader, fileName))
        {
            var serializedFile = new SerializedFile(singleReader, fileName);
            OnSerializedFile(serializedFile);
        }
        else
        {
            ms.Position = 0;
            OnResourceFile(Path.GetFileName(fileName), ms);
        }

        OnLoadCompleted();
    }

    protected virtual void OnLoadCompleted()
    {
    }

    private static byte[] ReadAllBytes(Stream stream)
    {
        if (stream is MemoryStream ms && ms.Position == 0 && ms.TryGetBuffer(out var seg) && seg.Offset == 0 && seg.Count == seg.Array!.Length)
            return seg.Array;

        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
