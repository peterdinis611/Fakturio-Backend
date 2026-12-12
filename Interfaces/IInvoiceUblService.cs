using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Interfaces;

public interface IInvoiceUblService
{
    Task<ServiceResult<InvoiceUblFile>> GenerateUblAsync(Guid id, CancellationToken ct = default);

    Task<ServiceResult<InvoiceUblFile>> GenerateForCompanyAsync(
        Guid companyId,
        Guid id,
        CancellationToken ct = default);

    Task<ServiceResult<UblValidationResult>> ValidateAsync(Guid id, CancellationToken ct = default);
}

public record InvoiceUblFile(byte[] Content, string FileName, string ContentType = "application/xml");
