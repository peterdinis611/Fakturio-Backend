using Fakturio.Api.Dtos;
using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Controllers;

[Route("api/gdpr")]
public sealed class GdprController(IGdprService gdpr) : ApiControllerBase
{
    /// <summary>ZIP export of account + company-scoped business data (GDPR Art. 15/20).</summary>
    [HttpGet("export.zip")]
    [Produces("application/zip")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> Export(CancellationToken ct)
        => (await gdpr.ExportMyDataAsync(ct)).ToFileResult(this);

    /// <summary>
    /// Permanently delete the user. Company data is wiped only for companies where the user is Owner.
    /// </summary>
    [HttpPost("delete-account")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> DeleteAccount(
        [FromBody] DeleteAccountRequest request,
        CancellationToken ct)
        => (await gdpr.DeleteMyAccountAsync(request, ct)).ToActionResult(this);

    [HttpPost("leave-company")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> LeaveCompany(
        [FromBody] LeaveCompanyRequest request,
        CancellationToken ct)
        => (await gdpr.LeaveCompanyAsync(request, ct)).ToActionResult(this);

    [HttpPost("erase-company")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> EraseCompany(
        [FromBody] EraseCompanyRequest request,
        CancellationToken ct)
        => (await gdpr.EraseCompanyAsync(request, ct)).ToActionResult(this);
}
