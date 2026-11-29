using System.Security.Cryptography;
using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Invoices;

public sealed class InvoicePublicLinkService(
    AppDbContext db,
    ITenantContext tenant,
    IAuditLogService audit) : IInvoicePublicLinkService
{
    public async Task<ServiceResult<PublicLinkResponse>> GetAsync(
        Guid invoiceId,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var invoice = await db.Invoices.AsNoTracking()
            .Where(i => i.Id == invoiceId && i.CompanyId == companyId)
            .Select(i => new
            {
                i.PublicLinkEnabled,
                i.PublicAccessToken,
                i.PublicLinkExpiresAt,
                i.PublicLinkViewCount,
                i.PublicLinkLastViewedAt,
                i.Status,
            })
            .FirstOrDefaultAsync(ct);

        if (invoice is null)
            return ServiceResult<PublicLinkResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        var enabled = invoice.PublicLinkEnabled && !IsExpired(invoice.PublicLinkExpiresAt);
        return ServiceResult<PublicLinkResponse>.Ok(ToResponse(
            enabled,
            enabled ? invoice.PublicAccessToken : null,
            invoice.PublicLinkExpiresAt,
            invoice.PublicLinkViewCount,
            invoice.PublicLinkLastViewedAt));
    }

    public async Task<ServiceResult<PublicLinkResponse>> SetAsync(
        Guid invoiceId,
        SetPublicLinkRequest request,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.CompanyId == companyId, ct);

        if (invoice is null)
            return ServiceResult<PublicLinkResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        if (invoice.Status == InvoiceStatus.Draft)
            return ServiceResult<PublicLinkResponse>.BadRequest(
                "Public link is only available for issued documents.",
                ErrorCodes.BadRequest);

        if (request.Enabled)
        {
            invoice.PublicLinkEnabled = true;
            invoice.PublicAccessToken ??= GenerateToken();
            if (request.ExpiresInDays is int days)
            {
                days = Math.Clamp(days, 1, 365);
                invoice.PublicLinkExpiresAt = DateTime.UtcNow.AddDays(days);
            }
            else if (invoice.PublicLinkExpiresAt is null)
            {
                // Default TTL 90 days when enabling without explicit expiry.
                invoice.PublicLinkExpiresAt = DateTime.UtcNow.AddDays(90);
            }
        }
        else
        {
            invoice.PublicLinkEnabled = false;
            invoice.PublicAccessToken = null;
            invoice.PublicLinkExpiresAt = null;
        }

        invoice.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            request.Enabled ? AuditAction.PublicLinkEnabled : AuditAction.PublicLinkDisabled,
            "Invoice",
            invoice.Id,
            invoice.Number,
            request.Enabled
                ? $"Verejný odkaz zapnutý (exp {invoice.PublicLinkExpiresAt:u})."
                : "Verejný odkaz vypnutý.",
            companyId,
            new { invoice.PublicLinkExpiresAt, request.ExpiresInDays },
            ct);

        return ServiceResult<PublicLinkResponse>.Ok(ToResponse(
            invoice.PublicLinkEnabled,
            invoice.PublicLinkEnabled ? invoice.PublicAccessToken : null,
            invoice.PublicLinkExpiresAt,
            invoice.PublicLinkViewCount,
            invoice.PublicLinkLastViewedAt));
    }

    public async Task<ServiceResult<PublicLinkResponse>> RotateAsync(
        Guid invoiceId,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.CompanyId == companyId, ct);

        if (invoice is null)
            return ServiceResult<PublicLinkResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        if (!invoice.PublicLinkEnabled || string.IsNullOrWhiteSpace(invoice.PublicAccessToken))
            return ServiceResult<PublicLinkResponse>.BadRequest(
                "Public link is not enabled.",
                ErrorCodes.BadRequest);

        invoice.PublicAccessToken = GenerateToken();
        invoice.PublicLinkViewCount = 0;
        invoice.PublicLinkLastViewedAt = null;
        invoice.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            AuditAction.PublicLinkRotated,
            "Invoice",
            invoice.Id,
            invoice.Number,
            "Verejný odkaz rotovaný (nový token).",
            companyId,
            new { invoice.PublicLinkExpiresAt },
            ct);

        return ServiceResult<PublicLinkResponse>.Ok(ToResponse(
            true,
            invoice.PublicAccessToken,
            invoice.PublicLinkExpiresAt,
            invoice.PublicLinkViewCount,
            invoice.PublicLinkLastViewedAt));
    }

    public async Task<ServiceResult<RevokeAllPublicLinksResponse>> RevokeAllAsync(
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var count = await db.Invoices
            .Where(i => i.CompanyId == companyId && i.PublicLinkEnabled)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(i => i.PublicLinkEnabled, false)
                    .SetProperty(i => i.PublicAccessToken, (string?)null)
                    .SetProperty(i => i.PublicLinkExpiresAt, (DateTime?)null)
                    .SetProperty(i => i.UpdatedAt, DateTime.UtcNow),
                ct);

        await audit.WriteAsync(
            AuditAction.PublicLinksRevokedAll,
            "Company",
            companyId,
            null,
            $"Zrušených verejných odkazov: {count}.",
            companyId,
            new { count },
            ct);

        return ServiceResult<RevokeAllPublicLinksResponse>.Ok(new RevokeAllPublicLinksResponse(count));
    }

    internal static bool IsExpired(DateTime? expiresAt) =>
        expiresAt is { } exp && exp <= DateTime.UtcNow;

    private static PublicLinkResponse ToResponse(
        bool enabled,
        string? token,
        DateTime? expiresAt,
        int viewCount,
        DateTime? lastViewedAt) =>
        new(
            enabled,
            enabled ? token : null,
            enabled && !string.IsNullOrWhiteSpace(token) ? $"/p/{token}" : null,
            expiresAt,
            viewCount,
            lastViewedAt);

    private static string GenerateToken()
    {
        Span<byte> bytes = stackalloc byte[24];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
