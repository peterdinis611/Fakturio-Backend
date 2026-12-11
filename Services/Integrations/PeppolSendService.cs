using System.Net.Http.Headers;
using System.Text;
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

/// <summary>
/// Peppol send via HTTP access-point gateway (UBL 2.1), or sandbox audit queue.
/// Native AS4/SML/SMP wire is delegated to the configured access point.
/// </summary>
public sealed class PeppolSendService(
    AppDbContext db,
    ITenantContext tenant,
    IAuditLogService audit,
    IHttpClientFactory httpClientFactory,
    IOptions<PeppolOptions> options,
    IOptions<EInvoiceOptions> eInvoiceOptions) : IPeppolSendService
{
    public async Task<ServiceResult<PeppolSendResponse>> SendAsync(
        PeppolSendRequest request,
        CancellationToken ct = default)
    {
        if (!eInvoiceOptions.Value.Enabled)
        {
            return ServiceResult<PeppolSendResponse>.Fail(
                eInvoiceOptions.Value.ComingSoonMessage,
                StatusCodes.Status501NotImplemented,
                ErrorCodes.NotImplemented);
        }

        var opts = options.Value;
        var hasAccessPoint = !string.IsNullOrWhiteSpace(opts.AccessPointBaseUrl);

        if (!hasAccessPoint && !opts.SandboxSendEnabled)
        {
            return ServiceResult<PeppolSendResponse>.Fail(
                "Peppol send is not configured. Set Peppol:AccessPointBaseUrl or enable Peppol:SandboxSendEnabled.",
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
        var company = await db.CompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == companyId, ct);
        var invoice = await db.Invoices
            .Include(i => i.Items)
            .Include(i => i.Customer)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.CompanyId == companyId, ct);
        if (invoice is null)
        {
            return ServiceResult<PeppolSendResponse>.NotFound(
                "Invoice not found.",
                ErrorCodes.InvoiceNotFound);
        }

        var validation = UblInvoiceValidator.Validate(invoice);
        if (!validation.IsValid)
        {
            var msg = string.Join(" ", validation.Issues.Where(i => i.Severity == "error").Select(i => i.Message));
            return ServiceResult<PeppolSendResponse>.BadRequest(msg, ErrorCodes.BadRequest);
        }

        // Receiver: explicit request → customer stored id. Sender stays on company settings.
        var participant = FirstNonEmpty(request.ParticipantId, invoice.Customer?.PeppolParticipantId);

        var b2g = UblInvoiceValidator.B2GHints(invoice.Customer, participant);
        if (b2g.Count > 0 && string.IsNullOrWhiteSpace(participant))
        {
            return ServiceResult<PeppolSendResponse>.BadRequest(
                b2g[0].Message + " Nastav Peppol Participant ID na zákazníkovi alebo v požiadavke.",
                ErrorCodes.BadRequest);
        }

        var ublXml = UblInvoiceExport.Build(invoice);
        var ublBytes = Encoding.UTF8.GetBytes(ublXml);
        var messageId = Guid.NewGuid();

        var delivery = new InvoiceEDelivery
        {
            CompanyId = companyId,
            InvoiceId = invoice.Id,
            Channel = EDeliveryChannel.Peppol,
            Direction = EDeliveryDirection.Outbound,
            Status = EDeliveryStatus.Queued,
            Format = EDeliveryFormat.Ubl21,
            MessageId = messageId,
            ParticipantId = participant,
            Mode = hasAccessPoint ? "access-point" : "sandbox",
            Detail = "Peppol send queued.",
        };
        db.InvoiceEDeliveries.Add(delivery);
        await db.SaveChangesAsync(ct);

        if (hasAccessPoint)
        {
            return await SendViaAccessPointAsync(
                invoice,
                delivery,
                ublBytes,
                participant,
                company?.PeppolParticipantId,
                opts,
                ct);
        }

        delivery.Status = EDeliveryStatus.Queued;
        delivery.Detail = "Sandbox queue only — configure AccessPointBaseUrl for AS4 delivery.";
        delivery.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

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
                deliveryId = delivery.Id,
                invoiceId = invoice.Id,
                participantId = participant,
                senderParticipantId = company?.PeppolParticipantId,
                ublBytes = ublBytes.Length,
                mode = "sandbox",
            },
            ct);

        return ServiceResult<PeppolSendResponse>.Ok(
            new PeppolSendResponse(
                messageId,
                invoice.Id,
                "queued",
                "sandbox",
                "Sandbox queue only — AS4 delivery requires Peppol:AccessPointBaseUrl."),
            StatusCodes.Status202Accepted);
    }

    private async Task<ServiceResult<PeppolSendResponse>> SendViaAccessPointAsync(
        Invoice invoice,
        InvoiceEDelivery delivery,
        byte[] ublBytes,
        string? receiverParticipant,
        string? senderParticipant,
        PeppolOptions opts,
        CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient("peppol-ap");
        var baseUrl = opts.AccessPointBaseUrl!.TrimEnd('/') + "/";
        var path = string.IsNullOrWhiteSpace(opts.SendPath) ? "send" : opts.SendPath.TrimStart('/');
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(ublBytes)
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/xml") }
        }, "document", $"{invoice.Number}.ubl.xml");
        content.Add(new StringContent(invoice.Id.ToString()), "invoiceId");
        content.Add(new StringContent(delivery.MessageId.ToString()), "messageId");
        content.Add(new StringContent(UblInvoiceExport.CustomizationId), "documentTypeId");
        content.Add(new StringContent(UblInvoiceExport.ProfileId), "processId");
        if (!string.IsNullOrEmpty(receiverParticipant))
            content.Add(new StringContent(receiverParticipant), "participantId");
        if (!string.IsNullOrEmpty(receiverParticipant))
            content.Add(new StringContent(receiverParticipant), "receiverParticipantId");
        if (!string.IsNullOrEmpty(senderParticipant))
            content.Add(new StringContent(senderParticipant), "senderParticipantId");

        HttpResponseMessage response;
        try
        {
            response = await client.PostAsync(new Uri(new Uri(baseUrl), path), content, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            delivery.Status = EDeliveryStatus.Failed;
            delivery.ErrorMessage = ex.Message;
            delivery.Detail = "Peppol access point unreachable.";
            delivery.CompletedAt = DateTime.UtcNow;
            delivery.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            return ServiceResult<PeppolSendResponse>.Fail(
                $"Peppol access point unreachable: {ex.Message}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            delivery.Status = EDeliveryStatus.Failed;
            delivery.ErrorMessage = $"HTTP {(int)response.StatusCode}";
            delivery.ProviderResponse = Truncate(body);
            delivery.Detail = "Peppol access point rejected send.";
            delivery.CompletedAt = DateTime.UtcNow;
            delivery.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            await audit.WriteAsync(
                AuditAction.EInvoiceFailed,
                "Invoice",
                invoice.Id,
                invoice.Number,
                $"Peppol access point rejected send ({(int)response.StatusCode}).",
                delivery.CompanyId,
                new { messageId = delivery.MessageId, deliveryId = delivery.Id, body = Truncate(body) },
                ct);

            return ServiceResult<PeppolSendResponse>.Fail(
                $"Peppol access point returned {(int)response.StatusCode}.",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        delivery.Status = EDeliveryStatus.Submitted;
        delivery.ExternalId = TryExtractProviderId(body);
        delivery.ProviderResponse = Truncate(body);
        delivery.Detail = "Document submitted to configured Peppol access point (AS4 delegated).";
        delivery.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            AuditAction.EInvoiceSent,
            "Invoice",
            invoice.Id,
            invoice.Number,
            "Peppol document submitted to access point.",
            delivery.CompanyId,
            new
            {
                messageId = delivery.MessageId,
                deliveryId = delivery.Id,
                participantId = receiverParticipant,
                senderParticipantId = senderParticipant,
                ublBytes = ublBytes.Length,
                mode = "access-point",
                apStatus = (int)response.StatusCode,
            },
            ct);

        return ServiceResult<PeppolSendResponse>.Ok(
            new PeppolSendResponse(
                delivery.MessageId,
                invoice.Id,
                "submitted",
                "access-point",
                "Document submitted to configured Peppol access point."),
            StatusCodes.Status202Accepted);
    }

    private static string? TryExtractProviderId(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("providerDocumentId", out var p))
                return p.GetString();
            if (doc.RootElement.TryGetProperty("messageId", out var m))
                return m.GetString();
            if (doc.RootElement.TryGetProperty("id", out var id))
                return id.GetString();
        }
        catch (System.Text.Json.JsonException)
        {
            // ignore
        }

        return null;
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v))
                return v.Trim();
        }

        return null;
    }

    private static string Truncate(string value) =>
        value.Length <= 500 ? value : value[..500];
}
