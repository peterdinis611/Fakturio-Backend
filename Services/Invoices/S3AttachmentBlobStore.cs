using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Fakturio.Api.Configuration;
using Fakturio.Api.Interfaces;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Invoices;

/// <summary>S3 / MinIO-compatible attachment store.</summary>
public sealed class S3AttachmentBlobStore : IAttachmentBlobStore, IDisposable
{
    private readonly IAmazonS3 _client;
    private readonly AttachmentStorageOptions _options;
    private readonly ILogger<S3AttachmentBlobStore> _logger;

    public S3AttachmentBlobStore(
        IOptions<AttachmentStorageOptions> options,
        ILogger<S3AttachmentBlobStore> logger)
    {
        _options = options.Value;
        _logger = logger;
        var s3 = _options.S3 ?? throw new InvalidOperationException("AttachmentStorage:S3 is required.");
        if (string.IsNullOrWhiteSpace(s3.Bucket))
            throw new InvalidOperationException("AttachmentStorage:S3:Bucket is required.");

        var cfg = new AmazonS3Config
        {
            ForcePathStyle = s3.ForcePathStyle,
        };
        if (!string.IsNullOrWhiteSpace(s3.ServiceUrl))
            cfg.ServiceURL = s3.ServiceUrl;
        if (!string.IsNullOrWhiteSpace(s3.Region))
            cfg.AuthenticationRegion = s3.Region;

        var creds = new BasicAWSCredentials(s3.AccessKey, s3.SecretKey);
        _client = new AmazonS3Client(creds, cfg);
    }

    public async Task<string> SaveAsync(
        Guid companyId,
        Guid invoiceId,
        string fileName,
        Stream content,
        string contentType,
        CancellationToken ct = default)
    {
        var key = Key(companyId, invoiceId, fileName);
        var put = new PutObjectRequest
        {
            BucketName = _options.S3!.Bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
        };
        await _client.PutObjectAsync(put, ct);
        return key;
    }

    public async Task<byte[]?> ReadAsync(string storagePath, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _client.GetObjectAsync(_options.S3!.Bucket, storagePath, ct);
            await using var ms = new MemoryStream();
            await resp.ResponseStream.CopyToAsync(ms, ct);
            return ms.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string storagePath, CancellationToken ct = default)
    {
        try
        {
            await _client.DeleteObjectAsync(_options.S3!.Bucket, storagePath, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete S3 object {Key}", storagePath);
        }
    }

    public async Task DeleteCompanyPrefixAsync(Guid companyId, CancellationToken ct = default)
    {
        var prefix = $"attachments/{companyId:N}/";
        string? token = null;
        do
        {
            var list = await _client.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = _options.S3!.Bucket,
                Prefix = prefix,
                ContinuationToken = token,
            }, ct);

            if (list.S3Objects.Count > 0)
            {
                await _client.DeleteObjectsAsync(new DeleteObjectsRequest
                {
                    BucketName = _options.S3.Bucket,
                    Objects = list.S3Objects.Select(o => new KeyVersion { Key = o.Key }).ToList(),
                }, ct);
            }

            token = list.IsTruncated ? list.NextContinuationToken : null;
        } while (token is not null);
    }

    public void Dispose() => _client.Dispose();

    private static string Key(Guid companyId, Guid invoiceId, string fileName) =>
        $"attachments/{companyId:N}/{invoiceId:N}/{fileName}";
}
