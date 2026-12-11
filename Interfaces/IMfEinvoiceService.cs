using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IMfEinvoiceService
{
    Task<ServiceResult<MfEinvoiceLookupResponse>> SearchByIcoAsync(
        string ico,
        CancellationToken ct = default);

    Task<ServiceResult<MfSubmitResult>> SubmitXmlAsync(
        CompanySettings company,
        string ublXml,
        bool test,
        CancellationToken ct = default);

    Task<ServiceResult<MfEinvoiceInboxResponse>> ListUserInvoicesAsync(
        CompanySettings company,
        CancellationToken ct = default);

    Task<ServiceResult<MfInvoiceMeta?>> GetInvoiceMetaAsync(
        CompanySettings company,
        string externalId,
        CancellationToken ct = default);
}

public record MfSubmitResult(string? ExternalId, string RawBody, int StatusCode);

public record MfInvoiceMeta(
    string? Id,
    string? Format,
    string? CustomerIco,
    string? SupplierIco,
    string? IssueDate,
    bool Test);
