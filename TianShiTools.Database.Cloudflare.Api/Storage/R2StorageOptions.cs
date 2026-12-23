namespace TianShiTools.Database.Cloudflare.Api.Storage;

public sealed class R2StorageOptions
{
    public const string SectionName = "R2Storage";

    public bool Enabled { get; set; }
    public string ServiceUrl { get; set; } = string.Empty;
    public string BucketName { get; set; } = string.Empty;
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string Region { get; set; } = "auto";
    public bool ForcePathStyle { get; set; } = true;
    public string KeyPrefix { get; set; } = "endfield";

    /// <summary>
    /// Disabled by default for Cloudflare R2 to avoid Class A write amplification
    /// from 128 KiB range fragments.
    /// </summary>
    public bool EnableChkRangeCache { get; set; }

    /// <summary>
    /// Buffers larger than this threshold automatically spill from RAM to container /tmp disk.
    /// Default: 256 KiB.
    /// </summary>
    public int SpillToDiskThresholdBytes { get; set; } = 256 * 1024;

    /// <summary>
    /// Streams larger than this threshold use S3 Multipart Upload (5 MiB parts) instead of single PUT.
    /// Default: 8 MiB.
    /// </summary>
    public long MultipartUploadThresholdBytes { get; set; } = 8 * 1024 * 1024;

    /// <summary>
    /// Bounded low concurrency for disk-backed table preloading to stay within 1 GiB container RAM.
    /// </summary>
    public int PreloadTablesConcurrency { get; set; } = 3;

    public int I18nShardCount { get; set; } = 256;
    public int BundleShardCount { get; set; } = 256;
    public int AudioShardCount { get; set; } = 256;
    public int DialogShardCount { get; set; } = 64;

    public bool IsActive => Enabled && !string.IsNullOrWhiteSpace(BucketName);
}

public sealed class CloudflareApiOptions
{
    public const string SectionName = "CloudflareApi";

    /// <summary>
    /// Optional bearer token protecting /internal/* endpoints called by Workflows/Queues.
    /// </summary>
    public string InternalApiToken { get; set; } = string.Empty;

    /// <summary>
    /// When false (recommended for Cloudflare Containers), startup does not block on remote CDN calls;
    /// version metadata is hydrated lazily on first request or via /internal/preload.
    /// </summary>
    public bool BootstrapOnStartup { get; set; }
}
