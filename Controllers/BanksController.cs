using Fakturio.Api.Dtos;
using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Controllers;

/// <summary>National bank directory (SK / CZ) served from the database.</summary>
[Route("api/banks")]
public sealed class BanksController(IBankDirectoryService banks) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(BankCodeListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<BankCodeListResponse>> List(
        [FromQuery] string? country = "SK",
        CancellationToken ct = default)
        => (await banks.ListAsync(country, ct)).ToActionResult(this);

    [HttpGet("{code}")]
    [ProducesResponseType(typeof(BankCodeLookupResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<BankCodeLookupResponse>> Lookup(
        string code,
        [FromQuery] string? country = "SK",
        CancellationToken ct = default)
        => (await banks.LookupAsync(code, country, ct)).ToActionResult(this);
}
