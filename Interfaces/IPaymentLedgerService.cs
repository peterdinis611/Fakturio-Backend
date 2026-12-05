using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IPaymentLedgerService
{
    Task<ServiceResult<RecordPaymentResponse>> RecordAsync(
        Guid invoiceId,
        RecordPaymentRequest request,
        CancellationToken ct = default);

    Task<IReadOnlyList<InvoicePaymentResponse>> ListForInvoiceAsync(
        Guid invoiceId,
        CancellationToken ct = default);

    Task<IReadOnlyList<InvoicePaymentResponse>> ListUnallocatedAsync(CancellationToken ct = default);

    Task<IReadOnlyList<InvoicePaymentResponse>> ListFxPendingAsync(CancellationToken ct = default);

    Task<ServiceResult<RefreshFxResponse>> RefreshFxAsync(Guid paymentId, CancellationToken ct = default);

    Task<ServiceResult<RecordPaymentResponse>> AllocateAsync(
        Guid paymentId,
        AllocatePaymentRequest request,
        CancellationToken ct = default);

    Task<ServiceResult> DeleteAsync(Guid paymentId, CancellationToken ct = default);
}
