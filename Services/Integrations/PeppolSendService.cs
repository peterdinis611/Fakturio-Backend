using System.Net.Http.Headers;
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
/// Peppol send via HTTP access-point gateway, or sandbox audit queue.
/// Native AS4/SML/SMP wire is delegated to the configured access point.
/// </summary>
public sealed class PeppolSendService(
    AppDbContext db,
    ITenantContext tenant,
    IInvoiceIsdocService isdoc,
    IAuditLogService audit,
    IHttpClientFactory httpClientFactory,
    IOptions<PeppolOptions> options) : IPeppolSendService
{
    public async Task<ServiceResult<PeppolSendResponse>> SendAsync(
        PeppolSendRequest request,
        CancellationToken ct = default)
    {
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
        var invoice = await db.Invoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.CompanyId == companyId, ct);
        if (invoice is null)
        {
            return ServiceResult<PeppolSendResponse>.NotFound(
                "Invoice not found.",
                ErrorCodes.InvoiceNotFound);
        }

        var doc = await isdoc.GenerateIsdocAsync(request.InvoiceId, ct);
        if (!doc.Success || doc.Data is null)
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

        if (hasAccessPoint)
        {
            return await SendViaAccessPointAsync(
                invoice,
                doc.Data.Content,
                participant,
                messageId,
                companyId,
                opts,
                ct);
        }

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
                isdocBytes = doc.Data.Content.Length,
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

    private async Task<ServiceResult<PeppolSendResponse>> SendViaAccessPointAsync(
        Invoice invoice,
        byte[] isdocBytes,
        string? participant,
        Guid messageId,
        Guid companyId,
        PeppolOptions opts,
        CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient("peppol-ap");
        var baseUrl = opts.AccessPointBaseUrl!.TrimEnd('/') + "/";
        var path = string.IsNullOrWhiteSpace(opts.SendPath) ? "send" : opts.SendPath.TrimStart('/');
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(isdocBytes)
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/xml") }
        }, "document", $"{invoice.Number}.isdoc");
        content.Add(new StringContent(invoice.Id.ToString()), "invoiceId");
        content.Add(new StringContent(messageId.ToString()), "messageId");
        if (!string.IsNullOrEmpty(participant))
            content.Add(new StringContent(participant), "participantId");

        HttpResponseMessage response;
        try
        {
            response = await client.PostAsync(new Uri(new Uri(baseUrl), path), content, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return ServiceResult<PeppolSendResponse>.Fail(
                $"Peppol access point unreachable: {ex.Message}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            await audit.WriteAsync(
                AuditAction.PeppolSandboxQueued,
                "Invoice",
                invoice.Id,
                invoice.Number,
                $"Peppol access point rejected send ({(int)response.StatusCode}).",
                companyId,
                new { messageId, status = (int)response.StatusCode, body = Truncate(body) },
                ct);

            return ServiceResult<PeppolSendResponse>.Fail(
                $"Peppol access point returned {(int)response.StatusCode}.",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        await audit.WriteAsync(
            AuditAction.PeppolSandboxQueued,
            "Invoice",
            invoice.Id,
            invoice.Number,
            "Peppol document submitted to access point.",
            companyId,
            new
            {
                messageId,
                invoiceId = invoice.Id,
                participantId = participant,
                isdocBytes = isdocBytes.Length,
                mode = "access-point",
                apStatus = (int)response.StatusCode,
            },
            ct);

        return ServiceResult<PeppolSendResponse>.Ok(
            new PeppolSendResponse(
                messageId,
                invoice.Id,
                "submitted",
                "access-point",
                "Document submitted to configured Peppol access point."),
            StatusCodes.Status202Accepted);
    }

    private static string Truncate(string value) =>
        value.Length <= 500 ? value : value[..500];
}
