using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using BydTools.VFS;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TianShiTools.AssetBundle.Vfs;

public partial class VfsDirectory(ILogger<VfsDirectory> logger, IServiceProvider serviceProvider)
{
    private const string BundleManifestFilePath = "Data/Bundles/Windows/manifest.hgmmap";
    private const int DefaultLazyBlockLoadConcurrency = 16;

    private sealed class LazySourceState(
        IVfsFileSource fileSource,
        FrozenDictionary<string, string> availableBlockHashes)
    {
        public IVfsFileSource FileSource { get; } = fileSource;
        public FrozenDictionary<string, string> AvailableBlockHashes { get; } = availableBlockHashes;
        public ConcurrentDictionary<string, Task<VfsBlock?>> InFlightLoads { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly Lock _blocksLock = new();
    private FrozenDictionary<EVFSBlockType, VfsBlock> _vfsBlocks = FrozenDictionary<EVFSBlockType, VfsBlock>.Empty;
    private LazySourceState? _lazyState;

    public IEnumerable<EVFSBlockType> BlockTypes => Volatile.Read(ref _vfsBlocks).Keys;

    public VfsBlock this[EVFSBlockType index] => Volatile.Read(ref _vfsBlocks)[index];

    public bool Contains(EVFSBlockType index) => Volatile.Read(ref _vfsBlocks).ContainsKey(index);

    public bool TryGetValue(EVFSBlockType index, [NotNullWhen(true)]out VfsBlock? value)
        => Volatile.Read(ref _vfsBlocks).TryGetValue(index, out value);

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
        => Initialize(new DiskVfsFileSource(path ?? Environment.EndfieldDirectory));

    public void Initialize(IVfsFileSource fileSource)
    {
        ArgumentNullException.ThrowIfNull(fileSource);

        LogInitializingAssetsFromFolderPath(fileSource.SourceName);

        var blockHashes = fileSource.GetBlockHashes();
        var loaded = new ConcurrentDictionary<EVFSBlockType, VfsBlock>();

        Parallel.ForEach(blockHashes, blockHash =>
        {
            LogLoadingVfsBlockBlockdir(blockHash);
            var block = serviceProvider.GetRequiredService<VfsBlock>();
            if (!block.Initialize(fileSource, blockHash)) return;

            block.InitializeFileTree();
            loaded.TryAdd(block.Info.blockType, block);
        });

        var frozen = loaded.ToFrozenDictionary();
        ValidateRequiredBlocks(frozen);
        lock (_blocksLock)
        {
            Volatile.Write(ref _lazyState, null);
            Volatile.Write(ref _vfsBlocks, frozen);
        }
    }

    public Task InitializeAsync(string? path = null, CancellationToken cancellationToken = default)
        => InitializeAsync(new DiskVfsFileSource(path ?? Environment.EndfieldDirectory), cancellationToken);

    public async Task InitializeAsync(IVfsFileSource fileSource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSource);

        LogInitializingAssetsFromFolderPath(fileSource.SourceName);

        var blockHashes = await fileSource.GetBlockHashesAsync(cancellationToken).ConfigureAwait(false);
        var loaded = new ConcurrentDictionary<EVFSBlockType, VfsBlock>();

        var tasks = new Task[blockHashes.Count];
        for (var i = 0; i < blockHashes.Count; i++)
        {
            var blockHash = blockHashes[i];
            tasks[i] = LoadBlockAsync(fileSource, blockHash, loaded, cancellationToken);
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

        var frozen = loaded.ToFrozenDictionary();
        ValidateRequiredBlocks(frozen);
        lock (_blocksLock)
        {
            Volatile.Write(ref _lazyState, null);
            Volatile.Write(ref _vfsBlocks, frozen);
        }
    }

    /// <summary>
    /// Initializes this directory against <paramref name="fileSource"/> in on-demand (lazy) mode.
    /// Stores the source and its available block hashes, resets loaded blocks and <see cref="Manifest"/>,
    /// and does NOT download any <c>.blc</c> files until requested via <see cref="EnsureBlockLoadedAsync"/>
    /// or <see cref="EnsureBlocksLoadedAsync"/>.
    /// </summary>
    public async Task InitializeLazyAsync(IVfsFileSource fileSource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSource);

        LogInitializingAssetsFromFolderPath(fileSource.SourceName);

        var blockHashes = await fileSource.GetBlockHashesAsync(cancellationToken).ConfigureAwait(false);
        var available = new Dictionary<string, string>(blockHashes.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var blockHash in blockHashes)
        {
            available.TryAdd(blockHash, blockHash);
        }

        var newState = new LazySourceState(
            fileSource,
            available.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));

        lock (_blocksLock)
        {
            Volatile.Write(ref _lazyState, newState);
            Volatile.Write(ref _vfsBlocks, FrozenDictionary<EVFSBlockType, VfsBlock>.Empty);
            Manifest = null;
        }
    }

    /// <summary>
    /// Ensures the VFS block for <paramref name="blockType"/> is loaded and indexed.
    /// Uses thread-safe single-flight loading per block hash in lazy mode.
    /// Returns <see langword="null"/> if the block is not present in the configured source.
    /// </summary>
    public async Task<VfsBlock?> EnsureBlockLoadedAsync(
        EVFSBlockType blockType,
        CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _vfsBlocks).TryGetValue(blockType, out var existing))
            return existing;

        var lazyState = Volatile.Read(ref _lazyState);
        if (lazyState is null)
            return null;

        if (!VFSDumper.BlockHashMap.TryGetValue(blockType, out var mappedHash)
            || !lazyState.AvailableBlockHashes.TryGetValue(mappedHash, out var actualHash))
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var loadTask = lazyState.InFlightLoads.GetOrAdd(
            actualHash,
            static (hash, args) => args.Self.LoadSingleLazyBlockAsync(args.State, hash),
            (Self: this, State: lazyState));

        var loadedBlock = await loadTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (loadedBlock is null)
            return null;

        return loadedBlock.Info.blockType == blockType
            ? loadedBlock
            : (Volatile.Read(ref _vfsBlocks).TryGetValue(blockType, out var matched) ? matched : null);
    }

    /// <summary>
    /// Ensures all requested <paramref name="blockTypes"/> are loaded in parallel with bounded concurrency.
    /// </summary>
    public async Task EnsureBlocksLoadedAsync(
        IEnumerable<EVFSBlockType> blockTypes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blockTypes);

        var uniqueTypes = new List<EVFSBlockType>();
        var seen = new HashSet<EVFSBlockType>();
        foreach (var blockType in blockTypes)
        {
            if (seen.Add(blockType))
                uniqueTypes.Add(blockType);
        }

        if (uniqueTypes.Count == 0)
            return;

        var concurrency = Math.Min(DefaultLazyBlockLoadConcurrency, uniqueTypes.Count);
        using var semaphore = new SemaphoreSlim(concurrency, concurrency);

        var tasks = new Task[uniqueTypes.Count];
        for (var i = 0; i < uniqueTypes.Count; i++)
        {
            var blockType = uniqueTypes[i];
            tasks[i] = LoadBlockWithSemaphoreAsync(blockType, semaphore, cancellationToken);
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private async Task LoadBlockWithSemaphoreAsync(
        EVFSBlockType blockType,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureBlockLoadedAsync(blockType, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            semaphore.Release();
        }
    }

    private async Task<VfsBlock?> LoadSingleLazyBlockAsync(LazySourceState state, string blockHash)
    {
        try
        {
            LogLoadingVfsBlockBlockdir(blockHash);
            var block = serviceProvider.GetRequiredService<VfsBlock>();
            if (!await block.InitializeAsync(state.FileSource, blockHash).ConfigureAwait(false))
                return null;

            block.InitializeFileTree();

            lock (_blocksLock)
            {
                if (ReferenceEquals(_lazyState, state))
                {
                    var updated = new Dictionary<EVFSBlockType, VfsBlock>(_vfsBlocks)
                    {
                        [block.Info.blockType] = block
                    };
                    Volatile.Write(ref _vfsBlocks, updated.ToFrozenDictionary());
                }
            }

            return block;
        }
        finally
        {
            state.InFlightLoads.TryRemove(blockHash, out _);
        }
    }

    private async Task LoadBlockAsync(
        IVfsFileSource fileSource,
        string blockHash,
        ConcurrentDictionary<EVFSBlockType, VfsBlock> loaded,
        CancellationToken cancellationToken)
    {
        LogLoadingVfsBlockBlockdir(blockHash);
        var block = serviceProvider.GetRequiredService<VfsBlock>();
        if (!await block.InitializeAsync(fileSource, blockHash, cancellationToken).ConfigureAwait(false))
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
            || !manifestBlock.TryGetFile(BundleManifestFilePath, out var manifestFile)) return;

        LogLoadingManifest();
        using var stream = manifestBlock.OpenVfsExtractStream(manifestFile);
        Manifest = VfsManifest.Of(ManifestDataBinary.ReadFromVfsStream(stream));
    }

    public async Task InitializeBundleAsync(CancellationToken cancellationToken = default)
    {
        var manifestBlock = await EnsureBlockLoadedAsync(EVFSBlockType.BundleManifest, cancellationToken)
            .ConfigureAwait(false);
        if (manifestBlock is null
            || !manifestBlock.TryGetFile(BundleManifestFilePath, out var manifestFile)) return;

        LogLoadingManifest();
        await using var stream = manifestBlock.OpenVfsExtractStream(manifestFile);
        var scheme = await ManifestDataBinary.ReadFromVfsStreamAsync(stream, cancellationToken).ConfigureAwait(false);
        Manifest = VfsManifest.Of(scheme);
    }

    /// <summary>
    /// Reads the raw (Brotli-compressed) <c>manifest.hgmmap</c> bytes from the <see cref="EVFSBlockType.BundleManifest"/>
    /// block in a single buffered read so callers can persist them in an external cache (e.g. S3).
    /// Returns <see langword="null"/> if the manifest block or file is not available.
    /// </summary>
    public async Task<byte[]?> ReadRawBundleManifestBytesAsync(CancellationToken cancellationToken = default)
    {
        var manifestBlock = await EnsureBlockLoadedAsync(EVFSBlockType.BundleManifest, cancellationToken)
            .ConfigureAwait(false);
        if (manifestBlock is null
            || !manifestBlock.TryGetFile(BundleManifestFilePath, out var manifestFile))
        {
            return null;
        }

        return await manifestBlock.ReadVfsBytesAsync(in manifestFile, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Hydrates <see cref="Manifest"/> directly from raw (Brotli-compressed) <c>manifest.hgmmap</c> bytes
    /// without touching the VFS <see cref="EVFSBlockType.BundleManifest"/> block.
    /// </summary>
    public async Task InitializeBundleFromManifestBytesAsync(
        byte[] compressedManifestBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compressedManifestBytes);

        LogLoadingManifest();
        var scheme = await ManifestDataBinary.ReadFromCompressedBytesAsync(compressedManifestBytes, cancellationToken)
            .ConfigureAwait(false);
        Manifest = VfsManifest.Of(scheme);
    }

    [LoggerMessage(LogLevel.Information, "Initializing assets from folder {path}")]
    partial void LogInitializingAssetsFromFolderPath(string path);

    [LoggerMessage(LogLevel.Information, "Loading VFS block: {blockDir}")]
    partial void LogLoadingVfsBlockBlockdir(string blockDir);

    [LoggerMessage(LogLevel.Information, "Loading bundle manifest")]
    partial void LogLoadingManifest();
}
