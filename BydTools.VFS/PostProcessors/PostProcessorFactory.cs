using BydTools.Utils;

namespace BydTools.VFS.PostProcessors;

/// <summary>
/// Creates and registers <see cref="IPostProcessor"/> instances
/// for each supported <see cref="EVFSBlockType"/>.
/// </summary>
public static class PostProcessorFactory
{
    
    public static Dictionary<EVFSBlockType, IPostProcessor> CreateProcessors(ILogger logger, Dictionary<EVFSBlockType, IPostProcessor>? customProcessors = null)
    {
        var processors = new Dictionary<EVFSBlockType, IPostProcessor>(customProcessors ?? [])
        {
            { EVFSBlockType.Table, new SparkBufferPostProcessor(logger) },
            { EVFSBlockType.JsonData, new JsonPostProcessor(logger) },
            { EVFSBlockType.Video, new VideoPostProcessor(logger) },
            { EVFSBlockType.BundleManifest, new BundleManifestProcessor() },
        };

        var luaProcessor = LuaPostProcessor.TryCreate(logger);
        if (luaProcessor != null)
            processors[EVFSBlockType.Lua] = luaProcessor;

        return processors;
    }
}
