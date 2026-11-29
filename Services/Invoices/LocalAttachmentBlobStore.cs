using Fakturio.Api.Configuration;
using Fakturio.Api.Interfaces;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Invoices;

public sealed class LocalAttachmentBlobStore(
    IWebHostEnvironment env,
    IOptions<AttachmentStorageOptions> options,
    ILogger<LocalAttachmentBlobStore> logger) : IAttachmentBlobStore
{
    public async Task<string> SaveAsync(
        Guid companyId,
        Guid invoiceId,
        string fileName,
        Stream content,
        string contentType,
        CancellationToken ct = default)
    {
        var dir = GetInvoiceDirectory(companyId, invoiceId);
        Directory.CreateDirectory(dir);
        var absolutePath = Path.Combine(dir, fileName);
        await using (var stream = File.Create(absolutePath))
            await content.CopyToAsync(stream, ct);

        return Path.Combine("attachments", companyId.ToString("N"), invoiceId.ToString("N"), fileName)
            .Replace('\\', '/');
    }

    public async Task<byte[]?> ReadAsync(string storagePath, CancellationToken ct = default)
    {
        var absolute = ResolveAbsolute(storagePath);
        if (!File.Exists(absolute))
            return null;
        return await File.ReadAllBytesAsync(absolute, ct);
    }

    public Task DeleteAsync(string storagePath, CancellationToken ct = default)
    {
        try
        {
            var absolute = ResolveAbsolute(storagePath);
            if (File.Exists(absolute))
                File.Delete(absolute);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to delete attachment {Path}", storagePath);
        }

        return Task.CompletedTask;
    }

    public Task DeleteCompanyPrefixAsync(Guid companyId, CancellationToken ct = default)
    {
        try
        {
            var dir = Path.Combine(GetRoot(), "attachments", companyId.ToString("N"));
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to delete attachment folder for company {CompanyId}", companyId);
        }

        return Task.CompletedTask;
    }

    private string GetInvoiceDirectory(Guid companyId, Guid invoiceId) =>
        Path.Combine(GetRoot(), "attachments", companyId.ToString("N"), invoiceId.ToString("N"));

    private string GetRoot()
    {
        var root = options.Value.RootPath;
        return Path.IsPathRooted(root) ? root : Path.Combine(env.ContentRootPath, root);
    }

    private string ResolveAbsolute(string relative)
    {
        var basePath = GetRoot();
        var combined = Path.GetFullPath(Path.Combine(basePath, relative.Replace('/', Path.DirectorySeparatorChar)));
        var rootFull = Path.GetFullPath(basePath);
        if (!combined.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid attachment path.");
        return combined;
    }
}
