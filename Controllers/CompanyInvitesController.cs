using System.Security.Claims;
using Fakturio.Api.Dtos;
using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Controllers;

[Route("api/company/invites")]
public sealed class CompanyInvitesController(ICompanyInviteService invites) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CompanyInviteResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CompanyInviteResponse>>> List(CancellationToken ct)
        => (await invites.ListAsync(ct)).ToActionResult(this);

    [HttpPost]
    [ProducesResponseType(typeof(CompanyInviteResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<CompanyInviteResponse>> Create(
        [FromBody] CreateCompanyInviteRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        var result = await invites.CreateAsync(userId.Value, request, ct);
        return result.ToActionResult(this);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Revoke(Guid id, CancellationToken ct)
        => (await invites.RevokeAsync(id, ct)).ToActionResult(this);

    private Guid? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}

[ApiController]
[Route("api/invites")]
public sealed class PublicInvitesController(ICompanyInviteService invites) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("{token}")]
    [ProducesResponseType(typeof(CompanyInvitePreviewResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompanyInvitePreviewResponse>> Preview(
        string token,
        CancellationToken ct)
        => (await invites.PreviewAsync(token, ct)).ToActionResult(this);

    [AllowAnonymous]
    [HttpPost("{token}/accept")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> Accept(
        string token,
        [FromBody] AcceptCompanyInviteRequest? body,
        CancellationToken ct)
    {
        var request = (body ?? new AcceptCompanyInviteRequest(token)) with { Token = token };
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");
        return (await invites.AcceptAsync(currentUserId, request, ct)).ToActionResult(this);
    }
}
