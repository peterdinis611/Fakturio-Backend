using Fakturio.Api.Common;
using Fakturio.Api.Configuration;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Integrations;

public sealed class EDeliveryService(
    AppDbContext db,
    ITenantContext tenant,
    IMfEinvoiceService mf,
    IAuditLogService audit,
    IOptions<EInvoiceOptions> eInvoiceOptions) : IEDeliveryService
{
    private ServiceResult<T>? ComingSoonOrNull<T>()
    {
        if (eInvoiceOptions.Value.Enabled)
            return null;
        return ServiceResult<T>.Fail(
            eInvoiceOptions.Value.ComingSoonMessage,
            StatusCodes.Status501NotImplemented,
            ErrorCodes.NotImplemented);
    }

    public async Task<ServiceResult<EDeliveryListResponse>> ListForInvoiceAsync(
        Guid invoiceId,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var exists = await db.Invoices.AsNoTracking()
            .AnyAsync(i => i.Id == invoiceId && i.CompanyId == companyId, ct);
        if (!exists)
            return ServiceResult<EDeliveryListResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        var items = await db.InvoiceEDeliveries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.InvoiceId == invoiceId)
            .OrderByDescending(e => e.CreatedAt)
            .ToListAsync(ct);

        return ServiceResult<EDeliveryListResponse>.Ok(
            new EDeliveryListResponse(items.Select(EDeliveryMapper.ToResponse).ToList()));
    }

    public async Task<ServiceResult<MfEinvoiceSendResponse>> SendMfAsync(
        MfEinvoiceSendRequest request,
        CancellationToken ct = default)
    {
        if (ComingSoonOrNull<MfEinvoiceSendResponse>() is { } blocked)
            return blocked;

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var company = await db.CompanySettings.FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (company is null)
            return ServiceResult<MfEinvoiceSendResponse>.NotFound("Company not found.", ErrorCodes.NotFound);

        var invoice = await db.Invoices
            .Include(i => i.Items)
            .Include(i => i.Customer)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.CompanyId == companyId, ct);
        if (invoice is null)
            return ServiceResult<MfEinvoiceSendResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        var validation = UblInvoiceValidator.Validate(invoice);
        if (!validation.IsValid)
        {
            var msg = string.Join(" ", validation.Issues.Where(i => i.Severity == "error").Select(i => i.Message));
            return ServiceResult<MfEinvoiceSendResponse>.BadRequest(msg, ErrorCodes.BadRequest);
        }

        var xml = UblInvoiceExport.Build(invoice);
        var messageId = Guid.NewGuid();
        var delivery = new InvoiceEDelivery
        {
            CompanyId = companyId,
            InvoiceId = invoice.Id,
            Channel = EDeliveryChannel.Mf,
            Direction = EDeliveryDirection.Outbound,
            Status = EDeliveryStatus.Queued,
            Format = EDeliveryFormat.Ubl21,
            MessageId = messageId,
            IsTest = request.Test,
            Mode = request.Test ? "mf-test" : "mf",
            Detail = "Submitting UBL to MF eInvoice…",
        };
        db.InvoiceEDeliveries.Add(delivery);
        await db.SaveChangesAsync(ct);

        var submit = await mf.SubmitXmlAsync(company, xml, request.Test, ct);
        if (!submit.Success || submit.Data is null)
        {
            delivery.Status = EDeliveryStatus.Failed;
            delivery.ErrorMessage = submit.Error;
            delivery.Detail = "MF submit failed.";
            delivery.UpdatedAt = DateTime.UtcNow;
            delivery.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            await audit.WriteAsync(
                AuditAction.EInvoiceFailed,
                "Invoice",
                invoice.Id,
                invoice.Number,
                submit.Error ?? "MF send failed",
                companyId,
                new { deliveryId = delivery.Id, messageId, channel = "mf" },
                ct);

            return ServiceResult<MfEinvoiceSendResponse>.Fail(
                submit.Error ?? "MF send failed.",
                submit.StatusCode,
                submit.ErrorCode);
        }

        delivery.Status = EDeliveryStatus.Submitted;
        delivery.ExternalId = submit.Data.ExternalId;
        delivery.ProviderResponse = Truncate(submit.Data.RawBody, 4000);
        delivery.Detail = request.Test
            ? "Test invoice created in MF eInvoice."
            : "Invoice submitted to MF eInvoice (Súkromná zóna).";
        delivery.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            AuditAction.EInvoiceSent,
            "Invoice",
            invoice.Id,
            invoice.Number,
            delivery.Detail,
            companyId,
            new
            {
                deliveryId = delivery.Id,
                messageId,
                externalId = delivery.ExternalId,
                test = request.Test,
                channel = "mf",
            },
            ct);

        return ServiceResult<MfEinvoiceSendResponse>.Ok(
            new MfEinvoiceSendResponse(
                delivery.Id,
                messageId,
                invoice.Id,
                delivery.Status.ToString(),
                delivery.ExternalId,
                delivery.Mode ?? "mf",
                delivery.Detail ?? "",
                request.Test),
            StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<MfEinvoiceSendResponse>> CancelMfAsCreditNoteAsync(
        Guid invoiceId,
        CancellationToken ct = default)
    {
        if (ComingSoonOrNull<MfEinvoiceSendResponse>() is { } blocked)
            return blocked;

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var invoice = await db.Invoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.CompanyId == companyId, ct);
        if (invoice is null)
            return ServiceResult<MfEinvoiceSendResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        if (invoice.DocumentType != InvoiceDocumentType.CreditNote)
        {
            return ServiceResult<MfEinvoiceSendResponse>.BadRequest(
                "Storno cez MF = odoslanie dobropisu (credit note) ako UBL. Najprv vytvor dobropis k faktúre.",
                ErrorCodes.BadRequest);
        }

        var result = await SendMfAsync(new MfEinvoiceSendRequest(invoiceId, Test: false), ct);
        if (result.Success && result.Data is not null)
        {
            await audit.WriteAsync(
                AuditAction.EInvoiceCancelled,
                "Invoice",
                invoiceId,
                invoice.Number,
                "Credit note submitted to MF as e-invoice storno.",
                companyId,
                new { deliveryId = result.Data.DeliveryId },
                ct);
        }

        return result;
    }

    public async Task<ServiceResult<MfEinvoiceInboxResponse>> SyncMfInboxAsync(
        CancellationToken ct = default)
    {
        if (ComingSoonOrNull<MfEinvoiceInboxResponse>() is { } blocked)
            return blocked;

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var company = await db.CompanySettings.FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (company is null)
            return ServiceResult<MfEinvoiceInboxResponse>.NotFound("Company not found.", ErrorCodes.NotFound);

        var inbox = await mf.ListUserInvoicesAsync(company, ct);
        if (!inbox.Success || inbox.Data is null)
            return inbox;

        foreach (var item in inbox.Data.Invoices)
        {
            if (string.IsNullOrWhiteSpace(item.Id))
                continue;

            var exists = await db.InvoiceEDeliveries.AnyAsync(
                e => e.CompanyId == companyId
                     && e.Channel == EDeliveryChannel.Mf
                     && e.ExternalId == item.Id,
                ct);
            if (exists)
                continue;

            db.InvoiceEDeliveries.Add(new InvoiceEDelivery
            {
                CompanyId = companyId,
                InvoiceId = null,
                Channel = EDeliveryChannel.Mf,
                Direction = EDeliveryDirection.Inbound,
                Status = EDeliveryStatus.Accepted,
                Format = ParseFormat(item.Format),
                MessageId = Guid.NewGuid(),
                ExternalId = item.Id,
                IsTest = item.Test,
                Mode = "mf-inbox",
                Detail = $"Received · {item.SupplierName} → {item.CustomerName}",
                CompletedAt = DateTime.UtcNow,
            });
        }

        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            AuditAction.EInvoiceReceived,
            "Company",
            companyId,
            company.Name,
            $"MF inbox synced ({inbox.Data.Invoices.Count} items).",
            companyId,
            new { count = inbox.Data.Invoices.Count },
            ct);

        return inbox;
    }

    public async Task<ServiceResult<EDeliveryItemResponse>> RefreshStatusAsync(
        Guid deliveryId,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var delivery = await db.InvoiceEDeliveries
            .FirstOrDefaultAsync(e => e.Id == deliveryId && e.CompanyId == companyId, ct);
        if (delivery is null)
            return ServiceResult<EDeliveryItemResponse>.NotFound("Delivery not found.", ErrorCodes.NotFound);

        if (delivery.Channel == EDeliveryChannel.Mf && !string.IsNullOrWhiteSpace(delivery.ExternalId))
        {
            var company = await db.CompanySettings.FirstAsync(c => c.Id == companyId, ct);
            var meta = await mf.GetInvoiceMetaAsync(company, delivery.ExternalId, ct);
            if (meta.Success && meta.Data is not null)
            {
                delivery.Status = EDeliveryStatus.Accepted;
                delivery.Detail = $"MF meta OK · format={meta.Data.Format}";
                delivery.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
            else if (!meta.Success)
            {
                delivery.Detail = meta.Error;
                delivery.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }
        else if (delivery.Channel == EDeliveryChannel.Peppol)
        {
            // Access-point status polling is provider-specific; keep last known state.
            delivery.UpdatedAt = DateTime.UtcNow;
            delivery.Detail ??= "Peppol status: use access-point dashboard / webhooks for delivery reports.";
            await db.SaveChangesAsync(ct);
        }

        return ServiceResult<EDeliveryItemResponse>.Ok(EDeliveryMapper.ToResponse(delivery));
    }

    private static EDeliveryFormat ParseFormat(string? format) =>
        format?.Contains("d16b", StringComparison.OrdinalIgnoreCase) == true
            ? EDeliveryFormat.D16b
            : EDeliveryFormat.Ubl21;

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
