using Fakturio.Api.Common;
using Fakturio.Api.Dtos;
using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Controllers;

[Route("api/company")]
public sealed class CompanyController(ICompanyService company) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> Get(CancellationToken ct)
        => Ok(await company.GetAsync(ct));

    [HttpGet("summary")]
    [ProducesResponseType(typeof(CompanySummaryResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySummaryResponse>> Summary(CancellationToken ct)
        => Ok(await company.GetSummaryAsync(ct));

    [HttpGet("status")]
    [ProducesResponseType(typeof(CompanyCompletenessResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanyCompletenessResponse>> Status(CancellationToken ct)
        => Ok(await company.GetStatusAsync(ct));

    [HttpGet("bank")]
    [ProducesResponseType(typeof(CompanyBankResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanyBankResponse>> Bank(CancellationToken ct)
        => Ok(await company.GetBankAsync(ct));

    [HttpGet("einvoice")]
    [ProducesResponseType(typeof(CompanyEInvoiceSettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanyEInvoiceSettingsResponse>> GetEInvoice(CancellationToken ct)
        => Ok(await company.GetEInvoiceSettingsAsync(ct));

    [HttpPut("einvoice")]
    [ProducesResponseType(typeof(CompanyEInvoiceSettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanyEInvoiceSettingsResponse>> UpdateEInvoice(
        [FromBody] UpdateCompanyEInvoiceSettingsRequest request,
        CancellationToken ct)
        => (await company.UpdateEInvoiceSettingsAsync(request, ct)).ToActionResult(this);

    /// <summary>Generate RSA key pair for MF eInvoice API-Key auth (does not persist).</summary>
    [HttpPost("einvoice/generate-key")]
    [ProducesResponseType(typeof(MfEinvoiceKeyPairResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<MfEinvoiceKeyPairResponse>> GenerateMfKey(
        CancellationToken ct)
        => (await company.GenerateMfKeyPairAsync(ct)).ToActionResult(this);

    [HttpPut]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> Update(
        [FromBody] UpdateCompanySettingsRequest request,
        CancellationToken ct)
        => (await company.UpdateAsync(request, ct)).ToActionResult(this);

    [HttpPatch("defaults")]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> UpdateDefaults(
        [FromBody] UpdateCompanyDefaultsRequest request,
        CancellationToken ct)
        => (await company.UpdateDefaultsAsync(request, ct)).ToActionResult(this);

    [HttpPatch("bank")]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> UpdateBank(
        [FromBody] UpdateCompanyBankRequest request,
        CancellationToken ct)
        => (await company.UpdateBankAsync(request, ct)).ToActionResult(this);

    [HttpPatch("branding")]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> UpdateBranding(
        [FromBody] UpdateCompanyBrandingRequest request,
        CancellationToken ct)
        => (await company.UpdateBrandingAsync(request, ct)).ToActionResult(this);

    [HttpPatch("contact")]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> UpdateContact(
        [FromBody] UpdateCompanyContactRequest request,
        CancellationToken ct)
        => (await company.UpdateContactAsync(request, ct)).ToActionResult(this);

    [HttpPost("logo")]
    [RequestSizeLimit(2 * 1024 * 1024 + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2 * 1024 * 1024 + 64 * 1024)]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> UploadLogo(
        IFormFile file,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(ApiProblemDetails.From(
                StatusCodes.Status400BadRequest,
                "Select a logo image.",
                ErrorCodes.BadRequest,
                HttpContext.Request.Path));
        }

        return (await company.UploadLogoAsync(file, ct)).ToActionResult(this);
    }

    [HttpDelete("logo")]
    [ProducesResponseType(typeof(CompanySettingsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanySettingsResponse>> DeleteLogo(CancellationToken ct)
        => (await company.DeleteLogoAsync(ct)).ToActionResult(this);

    [HttpGet("period-lock")]
    [ProducesResponseType(typeof(PeriodLockResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PeriodLockResponse>> GetPeriodLock(CancellationToken ct)
        => Ok(await company.GetPeriodLockAsync(ct));

    [HttpPut("period-lock")]
    [ProducesResponseType(typeof(PeriodLockResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PeriodLockResponse>> LockPeriod(
        [FromBody] SetPeriodLockRequest request,
        CancellationToken ct)
        => (await company.LockPeriodAsync(request, ct)).ToActionResult(this);

    [HttpDelete("period-lock")]
    [ProducesResponseType(typeof(PeriodLockResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PeriodLockResponse>> UnlockPeriod(CancellationToken ct)
        => (await company.UnlockPeriodAsync(ct)).ToActionResult(this);
}
