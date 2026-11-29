using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Mapping;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Auth;

public sealed class AuthService(
    AppDbContext db,
    JwtTokenService tokens,
    IAdminAccess adminAccess,
    IPasswordHasher<AppUser> passwordHasher,
    IAuditLogService audit,
    ITurnstileVerifier turnstile,
    IHttpContextAccessor httpContextAccessor,
    IHostEnvironment environment) : IAuthService
{
    public async Task<ServiceResult<AuthResponse>> RegisterAsync(
        RegisterRequest request,
        CancellationToken ct = default)
    {
        var email = NormalizeEmail(request.Email);
        if (email is null)
            return ServiceResult<AuthResponse>.BadRequest("E-mail je povinný.", ErrorCodes.BadRequest);

        var remoteIp = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        if (!await turnstile.VerifyAsync(request.TurnstileToken, remoteIp, ct))
        {
            return ServiceResult<AuthResponse>.BadRequest(
                "Overenie captcha zlyhalo. Skús to znova.",
                ErrorCodes.BadRequest);
        }

        // Admin emails are allowlisted in config — block public registration to prevent takeover.
        if (adminAccess.IsAdminEmail(email))
            return ServiceResult<AuthResponse>.BadRequest(
                "Tento e-mail nie je možné zaregistrovať.",
                ErrorCodes.BadRequest);

        if (string.IsNullOrWhiteSpace(request.Password) || !IsStrongPassword(request.Password))
            return ServiceResult<AuthResponse>.BadRequest(
                "Heslo musí mať aspoň 8 znakov, veľké a malé písmeno a špeciálny znak.",
                ErrorCodes.BadRequest);

        var exists = await db.Users.AnyAsync(u => u.Email == email, ct);
        if (exists)
            return ServiceResult<AuthResponse>.Conflict(
                "Účet s týmto e-mailom už existuje.",
                ErrorCodes.DuplicateEmail);

        var user = new AppUser
        {
            Email = email,
            FirstName = Normalize(request.FirstName),
            LastName = Normalize(request.LastName),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            LastSeenAt = DateTime.UtcNow
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return ServiceResult<AuthResponse>.Created(await BuildAuthResponseAsync(user, ct));
    }

    public async Task<ServiceResult<AuthResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken ct = default)
    {
        var email = NormalizeEmail(request.Email);
        if (email is null || string.IsNullOrWhiteSpace(request.Password))
            return ServiceResult<AuthResponse>.BadRequest(
                "E-mail a heslo sú povinné.",
                ErrorCodes.BadRequest);

        if (!environment.IsDevelopment()
            && string.Equals(email, DemoDataSeeder.Email, StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<AuthResponse>.Unauthorized(
                "Neplatný e-mail alebo heslo.",
                ErrorCodes.Unauthorized);
        }

        var remoteIp = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        if (!await turnstile.VerifyAsync(request.TurnstileToken, remoteIp, ct))
        {
            return ServiceResult<AuthResponse>.BadRequest(
                "Overenie captcha zlyhalo. Skús to znova.",
                ErrorCodes.BadRequest);
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
            return ServiceResult<AuthResponse>.Unauthorized(
                "Neplatný e-mail alebo heslo.",
                ErrorCodes.Unauthorized);

        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
            return ServiceResult<AuthResponse>.Unauthorized(
                "Neplatný e-mail alebo heslo.",
                ErrorCodes.Unauthorized);

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        user.LastSeenAt = DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var companyId = await db.CompanySettings.AsNoTracking()
            .Where(c => c.UserId == user.Id)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);

        if (companyId is Guid cid)
        {
            await audit.WriteAsync(
                AuditAction.LoginSucceeded,
                "Auth",
                user.Id,
                user.Email,
                "Prihlásenie úspešné.",
                cid,
                new { email = user.Email },
                ct);
        }
        else
        {
            await audit.WriteAsync(
                AuditAction.LoginSucceeded,
                "Auth",
                user.Id,
                user.Email,
                "Prihlásenie úspešné.",
                new { email = user.Email },
                ct);
        }

        return ServiceResult<AuthResponse>.Ok(await BuildAuthResponseAsync(user, ct));
    }

    public async Task<UserResponse?> GetMeAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return null;

        return UserMapper.ToResponse(user, adminAccess.IsAdminEmail(user.Email));
    }

    public async Task<ServiceResult<HubTokenResponse>> CreateHubTokenAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return ServiceResult<HubTokenResponse>.Unauthorized(
                "Neautorizovaný prístup.",
                ErrorCodes.Unauthorized);

        var companyId = await ResolvePrimaryCompanyIdAsync(userId, ct);
        var (token, expires) = tokens.CreateHubToken(user, companyId);
        return ServiceResult<HubTokenResponse>.Ok(new HubTokenResponse(token, expires));
    }

    public async Task<ServiceResult<IReadOnlyList<CompanyMembershipResponse>>> ListCompaniesAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var rows = await db.CompanyMemberships.AsNoTracking()
            .Where(m => m.UserId == userId)
            .Join(
                db.CompanySettings.AsNoTracking(),
                m => m.CompanyId,
                c => c.Id,
                (m, c) => new
                {
                    c.Id,
                    c.Name,
                    m.Role,
                    IsOwner = c.UserId == userId,
                })
            .OrderByDescending(r => r.IsOwner)
            .ThenBy(r => r.Name)
            .ToListAsync(ct);

        return ServiceResult<IReadOnlyList<CompanyMembershipResponse>>.Ok(
            rows.Select(r => new CompanyMembershipResponse(r.Id, r.Name, r.Role, r.IsOwner)).ToList());
    }

    public async Task<ServiceResult<AuthResponse>> SwitchCompanyAsync(
        Guid userId,
        Guid companyId,
        CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return ServiceResult<AuthResponse>.Unauthorized(
                "Neautorizovaný prístup.",
                ErrorCodes.Unauthorized);

        var member = await db.CompanyMemberships.AsNoTracking()
            .FirstOrDefaultAsync(m => m.UserId == userId && m.CompanyId == companyId, ct);
        if (member is null)
            return ServiceResult<AuthResponse>.Fail(
                "Nemáš prístup k tejto firme.",
                StatusCodes.Status403Forbidden,
                ErrorCodes.Forbidden);

        await audit.WriteAsync(
            AuditAction.CompanySwitched,
            "Company",
            companyId,
            null,
            "Prepnutie aktívnej firmy.",
            companyId,
            new { companyId, role = member.Role },
            ct);

        return ServiceResult<AuthResponse>.Ok(await BuildAuthResponseAsync(user, ct, companyId));
    }

    private async Task<AuthResponse> BuildAuthResponseAsync(
        AppUser user,
        CancellationToken ct,
        Guid? companyId = null)
    {
        companyId ??= await ResolvePrimaryCompanyIdAsync(user.Id, ct);
        var (token, expires) = tokens.CreateToken(user, companyId);
        return new AuthResponse(
            token,
            expires,
            UserMapper.ToResponse(user, adminAccess.IsAdminEmail(user.Email)),
            companyId);
    }

    private async Task<Guid?> ResolvePrimaryCompanyIdAsync(Guid userId, CancellationToken ct)
    {
        var owned = await db.CompanySettings.AsNoTracking()
            .Where(c => c.UserId == userId)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (owned is not null)
            return owned;

        return await db.CompanyMemberships.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.CreatedAt)
            .Select(m => (Guid?)m.CompanyId)
            .FirstOrDefaultAsync(ct);
    }

    private static string? NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsStrongPassword(string password)
    {
        if (password.Length < 8) return false;
        var hasUpper = false;
        var hasLower = false;
        var hasSpecial = false;
        foreach (var c in password)
        {
            if (char.IsUpper(c)) hasUpper = true;
            else if (char.IsLower(c)) hasLower = true;
            else if (!char.IsLetterOrDigit(c)) hasSpecial = true;
        }
        return hasUpper && hasLower && hasSpecial;
    }
}
