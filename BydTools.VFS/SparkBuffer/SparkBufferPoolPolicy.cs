using Microsoft.Extensions.ObjectPool;

namespace BydTools.VFS.SparkBuffer;

public class SparkBufferPoolPolicy : PooledObjectPolicy<SparkBuffer>
{
    public override SparkBuffer Create() => new();

    public override bool Return(SparkBuffer obj)
    {
        obj.manager.ClearTypeDefinitions();
        return true;
    }
}