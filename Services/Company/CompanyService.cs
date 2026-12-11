using System.Security.Cryptography;
using Fakturio.Api.Caching;
using Fakturio.Api.Common;
using Fakturio.Api.Configuration;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Mapping;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Company;

public class CompanyService(
    AppDbContext db,
    ICacheInvalidator cache,
    ILogoStorageService logos,
    ITenantContext tenant,
    IAuditLogService audit,
    IFioTokenProtector fioTokens,
    IIntegrationSecretProtector integrationSecrets,
    IOptions<PeppolOptions> peppolOptions,
    IOptions<EInvoiceOptions> eInvoiceOptions,
    ICompanyAccess access) : ICompanyService
{
    public async Task<CompanySettingsResponse> GetAsync(CancellationToken ct = default)
    {
        var company = await GetOrCreateAsync(ct);
        return CompanyMapper.ToResponse(company);
    }

    public async Task<CompanySummaryResponse> GetSummaryAsync(CancellationToken ct = default)
    {
        var company = await GetOrCreateAsync(ct);
        return CompanyMapper.ToSummary(company);
    }

    public async Task<CompanyCompletenessResponse> GetStatusAsync(CancellationToken ct = default)
    {
        var company = await GetOrCreateAsync(ct);
        return CompanyMapper.BuildCompleteness(company);
    }

    public async Task<CompanyBankResponse> GetBankAsync(CancellationToken ct = default)
    {
        var company = await GetOrCreateAsync(ct);
        return CompanyMapper.ToBank(company);
    }

    public async Task<CompanyEInvoiceSettingsResponse> GetEInvoiceSettingsAsync(
        CancellationToken ct = default)
    {
        var company = await GetOrCreateAsync(ct);
        return ToEInvoiceSettings(company);
    }

    public async Task<ServiceResult<CompanyEInvoiceSettingsResponse>> UpdateEInvoiceSettingsAsync(
        UpdateCompanyEInvoiceSettingsRequest request,
        CancellationToken ct = default)
    {
        if (!eInvoiceOptions.Value.Enabled)
        {
            return ServiceResult<CompanyEInvoiceSettingsResponse>.Fail(
                eInvoiceOptions.Value.ComingSoonMessage,
                StatusCodes.Status501NotImplemented,
                ErrorCodes.NotImplemented);
        }

        if (await RequireManageAsync(ct) is { } denied)
        {
            return ServiceResult<CompanyEInvoiceSettingsResponse>.Fail(
                denied.Error ?? "Forbidden.",
                denied.StatusCode,
                denied.ErrorCode);
        }

        var company = await GetOrCreateAsync(ct);

        if (request.MfEinvoiceUserId.HasValue)
            company.MfEinvoiceUserId = request.MfEinvoiceUserId.Value <= 0 ? null : request.MfEinvoiceUserId;

        if (request.MfEinvoiceUseDev.HasValue)
            company.MfEinvoiceUseDev = request.MfEinvoiceUseDev.Value;

        if (request.ClearMfPrivateKey == true)
            company.MfEinvoicePrivateKeyPem = null;
        else if (request.MfEinvoicePrivateKeyPem is not null)
        {
            company.MfEinvoicePrivateKeyPem = string.IsNullOrWhiteSpace(request.MfEinvoicePrivateKeyPem)
                ? null
                : integrationSecrets.Protect(request.MfEinvoicePrivateKeyPem);
        }

        if (request.PeppolParticipantId is not null)
        {
            company.PeppolParticipantId = string.IsNullOrWhiteSpace(request.PeppolParticipantId)
                ? null
                : request.PeppolParticipantId.Trim();
        }

        if (request.PeppolClientId is not null)
        {
            company.PeppolClientId = string.IsNullOrWhiteSpace(request.PeppolClientId)
                ? null
                : request.PeppolClientId.Trim();
        }

        if (request.ClearPeppolClientSecret == true)
            company.PeppolClientSecret = null;
        else if (request.PeppolClientSecret is not null)
        {
            company.PeppolClientSecret = string.IsNullOrWhiteSpace(request.PeppolClientSecret)
                ? null
                : integrationSecrets.Protect(request.PeppolClientSecret);
        }

        company.UpdatedAt = DateTime.UtcNow;
        await SaveAndInvalidateAsync(ct);
        await WriteCompanyUpdatedAsync(company, "einvoice", ct);
        return ServiceResult<CompanyEInvoiceSettingsResponse>.Ok(ToEInvoiceSettings(company));
    }

    public Task<ServiceResult<MfEinvoiceKeyPairResponse>> GenerateMfKeyPairAsync(
        CancellationToken ct = default)
    {
        if (!eInvoiceOptions.Value.Enabled)
        {
            return Task.FromResult(ServiceResult<MfEinvoiceKeyPairResponse>.Fail(
                eInvoiceOptions.Value.ComingSoonMessage,
                StatusCodes.Status501NotImplemented,
                ErrorCodes.NotImplemented));
        }

        // RSA 2048 PKCS#8 private + SubjectPublicKeyInfo public (MF serviceAccountPublicKey).
        using var rsa = RSA.Create(2048);
        var privatePem = rsa.ExportPkcs8PrivateKeyPem();
        var publicPem = rsa.ExportSubjectPublicKeyInfoPem();
        return Task.FromResult(ServiceResult<MfEinvoiceKeyPairResponse>.Ok(
            new MfEinvoiceKeyPairResponse(privatePem, publicPem)));
    }

    private CompanyEInvoiceSettingsResponse ToEInvoiceSettings(CompanySettings c)
    {
        var peppol = peppolOptions.Value;
        var eInvoice = eInvoiceOptions.Value;
        var hasAp = !string.IsNullOrWhiteSpace(peppol.AccessPointBaseUrl);
        var sendConfigured = eInvoice.Enabled && (hasAp || peppol.SandboxSendEnabled);
        var mode = !eInvoice.Enabled
            ? "coming-soon"
            : hasAp
                ? "access-point"
                : peppol.SandboxSendEnabled
                    ? "sandbox"
                    : "off";
        return new(
            c.MfEinvoiceUserId,
            !string.IsNullOrWhiteSpace(c.MfEinvoicePrivateKeyPem),
            c.MfEinvoiceUseDev,
            c.PeppolParticipantId,
            c.PeppolClientId,
            !string.IsNullOrWhiteSpace(c.PeppolClientSecret),
            eInvoice.Enabled
                && c.MfEinvoiceUserId is > 0
                && !string.IsNullOrWhiteSpace(c.MfEinvoicePrivateKeyPem),
            eInvoice.Enabled && !string.IsNullOrWhiteSpace(c.PeppolParticipantId),
            sendConfigured,
            mode,
            eInvoice.Enabled,
            eInvoice.ComingSoonMessage);
    }

    public async Task<ServiceResult<CompanySettingsResponse>> UpdateAsync(
        UpdateCompanySettingsRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return ServiceResult<CompanySettingsResponse>.BadRequest(
                "Company name is required.",
                ErrorCodes.BadRequest);

        if (request.IsVatPayer == true && string.IsNullOrWhiteSpace(request.IcDph))
            return ServiceResult<CompanySettingsResponse>.BadRequest(
                "IČ DPH is required when the company is a VAT payer.",
                ErrorCodes.BadRequest);

        if (await RequireManageAsync(ct) is { } denied)
            return Fail(denied);

        var company = await GetOrCreateAsync(ct);
        CompanyMapper.Apply(company, request);
        await SaveAndInvalidateAsync(ct);
        await WriteCompanyUpdatedAsync(company, "identity", ct);
        return ServiceResult<CompanySettingsResponse>.Ok(CompanyMapper.ToResponse(company));
    }

    public async Task<ServiceResult<CompanySettingsResponse>> UpdateDefaultsAsync(
        UpdateCompanyDefaultsRequest request,
        CancellationToken ct = default)
    {
        if (await RequireManageAsync(ct) is { } denied)
            return Fail(denied);

        var company = await GetOrCreateAsync(ct);
        CompanyMapper.ApplyDefaults(company, request);
        await SaveAndInvalidateAsync(ct);
        await WriteCompanyUpdatedAsync(company, "defaults", ct);
        return ServiceResult<CompanySettingsResponse>.Ok(CompanyMapper.ToResponse(company));
    }

    public async Task<ServiceResult<CompanySettingsResponse>> UpdateBankAsync(
        UpdateCompanyBankRequest request,
        CancellationToken ct = default)
    {
        if (await RequireManageAsync(ct) is { } denied)
            return Fail(denied);

        var company = await GetOrCreateAsync(ct);
        CompanyMapper.ApplyBank(company, request);
        if (request.FioBankToken is not null)
        {
            company.FioBankToken = string.IsNullOrWhiteSpace(request.FioBankToken)
                ? null
                : fioTokens.Protect(request.FioBankToken);
        }

        await SaveAndInvalidateAsync(ct);
        await WriteCompanyUpdatedAsync(company, "bank", ct);
        return ServiceResult<CompanySettingsResponse>.Ok(CompanyMapper.ToResponse(company));
    }

    public async Task<ServiceResult<CompanySettingsResponse>> UpdateBrandingAsync(
        UpdateCompanyBrandingRequest request,
        CancellationToken ct = default)
    {
        if (await RequireManageAsync(ct) is { } denied)
            return Fail(denied);

        var company = await GetOrCreateAsync(ct);
        CompanyMapper.ApplyBranding(company, request);
        await SaveAndInvalidateAsync(ct);
        await WriteCompanyUpdatedAsync(company, "branding", ct);
        return ServiceResult<CompanySettingsResponse>.Ok(CompanyMapper.ToResponse(company));
    }

    public async Task<ServiceResult<CompanySettingsResponse>> UpdateContactAsync(
        UpdateCompanyContactRequest request,
        CancellationToken ct = default)
    {
        if (await RequireManageAsync(ct) is { } denied)
            return Fail(denied);

        var company = await GetOrCreateAsync(ct);
        CompanyMapper.ApplyContact(company, request);
        await SaveAndInvalidateAsync(ct);
        await WriteCompanyUpdatedAsync(company, "contact", ct);
        return ServiceResult<CompanySettingsResponse>.Ok(CompanyMapper.ToResponse(company));
    }

    public async Task<ServiceResult<CompanySettingsResponse>> UploadLogoAsync(
        IFormFile file,
        CancellationToken ct = default)
    {
        var saved = await logos.SaveAsync(file, ct);
        if (!saved.Success || saved.Data is null)
            return ServiceResult<CompanySettingsResponse>.Fail(
                saved.Error ?? "Upload failed.",
                saved.StatusCode,
                saved.ErrorCode);

        if (await RequireManageAsync(ct) is { } denied)
            return Fail(denied);

        var company = await GetOrCreateAsync(ct);
        var previous = company.LogoUrl;
        company.LogoUrl = saved.Data;
        company.UpdatedAt = DateTime.UtcNow;
        await SaveAndInvalidateAsync(ct);

        if (!string.Equals(previous, saved.Data, StringComparison.OrdinalIgnoreCase))
            await logos.DeleteIfLocalAsync(previous, ct);

        await WriteCompanyUpdatedAsync(company, "logo", ct);
        return ServiceResult<CompanySettingsResponse>.Ok(CompanyMapper.ToResponse(company));
    }

    public async Task<ServiceResult<CompanySettingsResponse>> DeleteLogoAsync(
        CancellationToken ct = default)
    {
        if (await RequireManageAsync(ct) is { } denied)
            return Fail(denied);

        var company = await GetOrCreateAsync(ct);
        var previous = company.LogoUrl;
        company.LogoUrl = null;
        company.UpdatedAt = DateTime.UtcNow;
        await SaveAndInvalidateAsync(ct);
        await logos.DeleteIfLocalAsync(previous, ct);
        await WriteCompanyUpdatedAsync(company, "logo", ct);
        return ServiceResult<CompanySettingsResponse>.Ok(CompanyMapper.ToResponse(company));
    }

    public async Task<PeriodLockResponse> GetPeriodLockAsync(CancellationToken ct = default)
    {
        var company = await GetOrCreateAsync(ct);
        return new PeriodLockResponse(company.BooksLockedThrough);
    }

    public async Task<ServiceResult<PeriodLockResponse>> LockPeriodAsync(
        SetPeriodLockRequest request,
        CancellationToken ct = default)
    {
        if (await access.RequireAsync(CompanyPermission.LockPeriod, ct) is { } denied)
            return ServiceResult<PeriodLockResponse>.Fail(denied.Error!, denied.StatusCode, denied.ErrorCode);

        if (!AccountingPeriod.IsMonthEnd(request.Through))
            return ServiceResult<PeriodLockResponse>.BadRequest(
                "Lock date must be the last day of a month.",
                ErrorCodes.InvalidDateRange);

        var company = await GetOrCreateAsync(ct);
        if (company.BooksLockedThrough is { } current && request.Through < current)
            return ServiceResult<PeriodLockResponse>.Conflict(
                $"Books are already locked through {current:yyyy-MM-dd}. Unlock before moving the lock backward.",
                ErrorCodes.PeriodLocked);

        company.BooksLockedThrough = request.Through;
        company.UpdatedAt = DateTime.UtcNow;
        await SaveAndInvalidateAsync(ct);
        await audit.WriteAsync(
            AuditAction.PeriodLocked,
            "Company",
            company.Id,
            company.Ico,
            $"Účtovné obdobie uzamknuté do {request.Through:yyyy-MM-dd}.",
            company.Id,
            new { through = request.Through.ToString("yyyy-MM-dd") },
            ct);
        return ServiceResult<PeriodLockResponse>.Ok(new PeriodLockResponse(company.BooksLockedThrough));
    }

    public async Task<ServiceResult<PeriodLockResponse>> UnlockPeriodAsync(CancellationToken ct = default)
    {
        if (await access.RequireAsync(CompanyPermission.UnlockPeriod, ct) is { } denied)
            return ServiceResult<PeriodLockResponse>.Fail(denied.Error!, denied.StatusCode, denied.ErrorCode);

        var company = await GetOrCreateAsync(ct);
        company.BooksLockedThrough = null;
        company.UpdatedAt = DateTime.UtcNow;
        await SaveAndInvalidateAsync(ct);
        await audit.WriteAsync(
            AuditAction.PeriodUnlocked,
            "Company",
            company.Id,
            company.Ico,
            "Účtovné obdobie odomknuté.",
            company.Id,
            null,
            ct);
        return ServiceResult<PeriodLockResponse>.Ok(new PeriodLockResponse(null));
    }

    private async Task<ServiceResult?> RequireManageAsync(CancellationToken ct) =>
        await access.RequireAsync(CompanyPermission.ManageCompany, ct);

    private static ServiceResult<CompanySettingsResponse> Fail(ServiceResult error) =>
        ServiceResult<CompanySettingsResponse>.Fail(error.Error!, error.StatusCode, error.ErrorCode);

    private async Task WriteCompanyUpdatedAsync(
        CompanySettings company,
        string section,
        CancellationToken ct)
    {
        await audit.WriteAsync(
            AuditAction.CompanyUpdated,
            "Company",
            company.Id,
            company.Ico,
            $"Nastavenia firmy upravené ({section}).",
            company.Id,
            new { section, name = company.Name },
            ct);
    }

    private async Task<CompanySettings> GetOrCreateAsync(CancellationToken ct)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var company = await db.CompanySettings.FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (company is not null)
            return company;

        throw new InvalidOperationException($"Company {companyId} was not found.");
    }

    private async Task SaveAndInvalidateAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        var companyId = await tenant.GetCompanyIdAsync(ct);
        await cache.InvalidateCompanyAsync(companyId, ct);
        await cache.InvalidateReportsAsync(companyId, ct);
    }
}
