using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IEDeliveryService
{
    Task<ServiceResult<EDeliveryListResponse>> ListForInvoiceAsync(
        Guid invoiceId,
        CancellationToken ct = default);

    Task<ServiceResult<MfEinvoiceSendResponse>> SendMfAsync(
        MfEinvoiceSendRequest request,
        CancellationToken ct = default);

    /// <summary>
    /// MF has no delete — storno is a credit note UBL upload linked to the original delivery.
    /// </summary>
    Task<ServiceResult<MfEinvoiceSendResponse>> CancelMfAsCreditNoteAsync(
        Guid invoiceId,
        CancellationToken ct = default);

    Task<ServiceResult<MfEinvoiceInboxResponse>> SyncMfInboxAsync(CancellationToken ct = default);

    Task<ServiceResult<EDeliveryItemResponse>> RefreshStatusAsync(
        Guid deliveryId,
        CancellationToken ct = default);
}
