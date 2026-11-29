using Fakturio.Api.Common;
using Fakturio.Api.Configuration;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Integrations;

/// <summary>
/// Peppol AS4 send — production delivery is not implemented.
/// Optional sandbox mode enqueues an audit-backed message (HTTP 202) for client/contract testing.
/// </summary>
public sealed class PeppolSendService(
    AppDbContext db,
    ITenantContext tenant,
    IInvoiceIsdocService isdoc,
    IAuditLogService audit,
    IOptions<PeppolOptions> options) : IPeppolSendService
{
    public async Task<ServiceResult<PeppolSendResponse>> SendAsync(
        PeppolSendRequest request,
        CancellationToken ct = default)
    {
        if (!options.Value.SandboxSendEnabled)
        {
            return ServiceResult<PeppolSendResponse>.Fail(
                "Peppol AS4 send is not available yet. Download ISDOC and submit via your access point.",
                StatusCodes.Status501NotImplemented,
                ErrorCodes.NotImplemented);
        }

        if (request.InvoiceId == Guid.Empty)
        {
            return ServiceResult<PeppolSendResponse>.BadRequest(
                "InvoiceId is required.",
                ErrorCodes.BadRequest);
        }

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var invoice = await db.Invoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.CompanyId == companyId, ct);
        if (invoice is null)
        {
            return ServiceResult<PeppolSendResponse>.NotFound(
                "Invoice not found.",
                ErrorCodes.InvoiceNotFound);
        }

        // Prove the document can be serialized before claiming a sandbox queue.
        var doc = await isdoc.GenerateIsdocAsync(request.InvoiceId, ct);
        if (!doc.Success)
        {
            return ServiceResult<PeppolSendResponse>.Fail(
                doc.Error ?? "ISDOC generation failed.",
                doc.StatusCode,
                doc.ErrorCode);
        }

        var messageId = Guid.NewGuid();
        var participant = string.IsNullOrWhiteSpace(request.ParticipantId)
            ? null
            : request.ParticipantId.Trim();

        await audit.WriteAsync(
            AuditAction.PeppolSandboxQueued,
            "Invoice",
            invoice.Id,
            invoice.Number,
            "Peppol sandbox send queued (no AS4 delivery).",
            companyId,
            new
            {
                messageId,
                invoiceId = invoice.Id,
                participantId = participant,
                isdocBytes = doc.Data?.Content.Length ?? 0,
                mode = "sandbox",
            },
            ct);

        return ServiceResult<PeppolSendResponse>.Ok(
            new PeppolSendResponse(
                messageId,
                invoice.Id,
                "queued",
                "sandbox",
                "Sandbox queue only — AS4 delivery is not implemented."),
            StatusCodes.Status202Accepted);
    }
}
