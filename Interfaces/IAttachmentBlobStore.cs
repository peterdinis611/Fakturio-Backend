namespace Fakturio.Api.Interfaces;

public interface IAttachmentBlobStore
{
    /// <summary>Persists bytes; returns relative/storage key stored on InvoiceAttachment.StoragePath.</summary>
    Task<string> SaveAsync(
        Guid companyId,
        Guid invoiceId,
        string fileName,
        Stream content,
        string contentType,
        CancellationToken ct = default);

    Task<byte[]?> ReadAsync(string storagePath, CancellationToken ct = default);

    Task DeleteAsync(string storagePath, CancellationToken ct = default);

    Task DeleteCompanyPrefixAsync(Guid companyId, CancellationToken ct = default);
}
