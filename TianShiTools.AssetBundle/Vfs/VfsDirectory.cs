using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsDirectory(ILogger<VfsDirectory> logger, IServiceProvider serviceProvider)
{
    private FrozenDictionary<EVFSBlockType, VfsBlock> _vfsBlocks = FrozenDictionary<EVFSBlockType, VfsBlock>.Empty;

    public IEnumerable<EVFSBlockType> BlockTypes => _vfsBlocks.Keys;

    public VfsBlock this[EVFSBlockType index] => _vfsBlocks[index];

    public bool Contains(EVFSBlockType index) => _vfsBlocks.ContainsKey(index);

    public bool TryGetValue(EVFSBlockType index, [NotNullWhen(true)]out VfsBlock? value)
        => _vfsBlocks.TryGetValue(index, out value);

    public VfsManifest? Manifest { get; private set; }

    private static readonly FrozenSet<EVFSBlockType> RequiredBlocks = new HashSet<EVFSBlockType>
    {
        EVFSBlockType.Audio,
        EVFSBlockType.AudioChinese,
        EVFSBlockType.Lua,
        EVFSBlockType.JsonData,
        EVFSBlockType.Table,
        EVFSBlockType.Bundle,
        EVFSBlockType.BundleManifest,
    }.ToFrozenSet();

    public void Initialize(string? path = null)
    {
        path ??= Environment.EndfieldDirectory;

        LogInitializingAssetsFromFolderPath(path);

        var vfsDirPersistentPath = Path.Combine(path, "Persistent", "VFS");
        var blockDirs = Directory.GetDirectories(vfsDirPersistentPath);
        var loaded = new ConcurrentDictionary<EVFSBlockType, VfsBlock>();

        Parallel.ForEach(blockDirs, blockDir =>
        {
            LogLoadingVfsBlockBlockdir(blockDir);
            var block = serviceProvider.GetRequiredService<VfsBlock>();
            if (!block.Initialize(path, Path.GetFileName(blockDir))) return;

            block.InitializeFileTree();
            loaded.TryAdd(block.Info.blockType, block);
        });

        var frozen = loaded.ToFrozenDictionary();
        ValidateRequiredBlocks(frozen);
        Volatile.Write(ref _vfsBlocks, frozen);
    }

    public async Task InitializeAsync(string? path = null, CancellationToken cancellationToken = default)
    {
        path ??= Environment.EndfieldDirectory;

        LogInitializingAssetsFromFolderPath(path);

        var vfsDirPersistentPath = Path.Combine(path, "Persistent", "VFS");
        var blockDirs = Directory.GetDirectories(vfsDirPersistentPath);
        var loaded = new ConcurrentDictionary<EVFSBlockType, VfsBlock>();

        var tasks = new Task[blockDirs.Length];
        for (var i = 0; i < blockDirs.Length; i++)
        {
            var blockDir = blockDirs[i];
            tasks[i] = LoadBlockAsync(path, blockDir, loaded, cancellationToken);
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

        var frozen = loaded.ToFrozenDictionary();
        ValidateRequiredBlocks(frozen);
        Volatile.Write(ref _vfsBlocks, frozen);
    }

    private async Task LoadBlockAsync(
        string basePath,
        string blockDir,
        ConcurrentDictionary<EVFSBlockType, VfsBlock> loaded,
        CancellationToken cancellationToken)
    {
        LogLoadingVfsBlockBlockdir(blockDir);
        var block = serviceProvider.GetRequiredService<VfsBlock>();
        if (!await block.InitializeAsync(basePath, Path.GetFileName(blockDir), cancellationToken).ConfigureAwait(false))
            return;

        block.InitializeFileTree();
        loaded.TryAdd(block.Info.blockType, block);
    }

    private static void ValidateRequiredBlocks(FrozenDictionary<EVFSBlockType, VfsBlock> blocks)
    {
        foreach (var required in RequiredBlocks)
        {
            if (!blocks.ContainsKey(required))
                throw new Exception("Missing required blocks");
        }
    }

    public void InitializeBundle()
    {
        if (!TryGetValue(EVFSBlockType.BundleManifest, out var manifestBlock)
            || !manifestBlock.TryGetFile("Data/Bundles/Windows/manifest.hgmmap", out var manifestFile)) return;

        LogLoadingManifest();
        using var stream = manifestBlock.OpenVfsExtractStream(manifestFile);
        Manifest = VfsManifest.Of(ManifestDataBinary.ReadFromVfsStream(stream));
    }

    public async Task InitializeBundleAsync(CancellationToken cancellationToken = default)
    {
        if (!TryGetValue(EVFSBlockType.BundleManifest, out var manifestBlock)
            || !manifestBlock.TryGetFile("Data/Bundles/Windows/manifest.hgmmap", out var manifestFile)) return;

        LogLoadingManifest();
        await using var stream = manifestBlock.OpenVfsExtractStream(manifestFile);
        var scheme = await ManifestDataBinary.ReadFromVfsStreamAsync(stream, cancellationToken).ConfigureAwait(false);
        Manifest = VfsManifest.Of(scheme);
    }

    [LoggerMessage(LogLevel.Information, "Initializing assets from folder {path}")]
    partial void LogInitializingAssetsFromFolderPath(string path);

    [LoggerMessage(LogLevel.Information, "Loading VFS block: {blockDir}")]
    partial void LogLoadingVfsBlockBlockdir(string blockDir);

    [LoggerMessage(LogLevel.Information, "Loading bundle manifest")]
    partial void LogLoadingManifest();
}
