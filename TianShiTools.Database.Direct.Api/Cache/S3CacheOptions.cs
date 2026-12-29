namespace TianShiTools.Database.Direct.Api.Cache;

public sealed class S3CacheOptions
{
    public const string SectionName = "S3Cache";

    public bool Enabled { get; set; }
    public string ServiceUrl { get; set; } = string.Empty;
    public string BucketName { get; set; } = string.Empty;
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string Region { get; set; } = "us-east-1";
    public bool ForcePathStyle { get; set; } = true;
    public string KeyPrefix { get; set; } = "endfield-direct";
    public bool PreloadTables { get; set; }
    public int PreloadTablesConcurrency { get; set; } = 16;

    public bool IsActive => Enabled && !string.IsNullOrWhiteSpace(BucketName);
}
