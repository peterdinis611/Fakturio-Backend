using System.Security.Claims;
using Fakturio.Api.Common;
using Fakturio.Api.Dtos;
using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fakturio.Api.Controllers;

[Route("api/auth")]
public sealed class AuthController(IAuthService auth) : ApiControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthResponse>> Register(
        [FromBody] RegisterRequest request,
        CancellationToken ct)
        => (await auth.RegisterAsync(request, ct)).ToActionResult(this);

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken ct)
        => (await auth.LoginAsync(request, ct)).ToActionResult(this);

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserResponse>> Me(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        return OkOrNotFound(
            await auth.GetMeAsync(userId.Value, ct),
            "User not found.",
            ErrorCodes.NotFound);
    }

    /// <summary>Short-lived JWT for SignalR (claim tok=hub). Session JWT must not leave the BFF.</summary>
    [Authorize]
    [HttpGet("hub-token")]
    [ProducesResponseType(typeof(HubTokenResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<HubTokenResponse>> HubToken(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        return (await auth.CreateHubTokenAsync(userId.Value, ct)).ToActionResult(this);
    }

    [Authorize]
    [HttpGet("companies")]
    [ProducesResponseType(typeof(IReadOnlyList<CompanyMembershipResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CompanyMembershipResponse>>> Companies(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        return (await auth.ListCompaniesAsync(userId.Value, ct)).ToActionResult(this);
    }

    [Authorize]
    [HttpPost("switch-company")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> SwitchCompany(
        [FromBody] SwitchCompanyRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        return (await auth.SwitchCompanyAsync(userId.Value, request.CompanyId, ct)).ToActionResult(this);
    }

    private Guid? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
