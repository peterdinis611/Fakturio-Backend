namespace Fakturio.Api.Configuration;

public sealed class AttachmentStorageOptions
{
    public const string SectionName = "AttachmentStorage";

    /// <summary>Local (default) or S3 (MinIO-compatible).</summary>
    public string Provider { get; set; } = "Local";

    public string RootPath { get; set; } = "uploads";

    /// <summary>Max file size (default 8 MB).</summary>
    public long MaxBytes { get; set; } = 8 * 1024 * 1024;

    public string[] AllowedContentTypes { get; set; } =
    [
        "image/png",
        "image/jpeg",
        "image/jpg",
        "image/webp",
        "application/pdf",
        "image/heic",
        "image/heif",
    ];

    public S3AttachmentOptions S3 { get; set; } = new();
}

public sealed class S3AttachmentOptions
{
    public string Bucket { get; set; } = "";
    public string? ServiceUrl { get; set; }
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";
    public string Region { get; set; } = "auto";
    public bool ForcePathStyle { get; set; } = true;
}
