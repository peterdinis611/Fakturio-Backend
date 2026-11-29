using System.Security.Cryptography;
using Fakturio.Api.Common;
using Fakturio.Api.Configuration;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Mapping;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Auth;
using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Company;

public sealed class CompanyInviteService(
    AppDbContext db,
    ITenantContext tenant,
    IAuditLogService audit,
    IEmailSender emailSender,
    IPasswordHasher<AppUser> passwordHasher,
    JwtTokenService tokens,
    IAdminAccess adminAccess,
    IOptions<EmailOptions> emailOptions) : ICompanyInviteService
{
    private static readonly TimeSpan InviteTtl = TimeSpan.FromDays(7);

    public async Task<ServiceResult<IReadOnlyList<CompanyInviteResponse>>> ListAsync(
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        if (!await IsAdminOrOwnerAsync(companyId, ct))
            return ServiceResult<IReadOnlyList<CompanyInviteResponse>>.Fail(
                "Iba Owner/Admin môže spravovať pozvánky.",
                StatusCodes.Status403Forbidden,
                ErrorCodes.Forbidden);

        var rows = await db.CompanyInvites.AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.AcceptedAt == null)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);

        return ServiceResult<IReadOnlyList<CompanyInviteResponse>>.Ok(
            rows.Select(ToResponse).ToList());
    }

    public async Task<ServiceResult<CompanyInviteResponse>> CreateAsync(
        Guid invitedByUserId,
        CreateCompanyInviteRequest request,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        if (!await IsAdminOrOwnerAsync(companyId, ct))
            return ServiceResult<CompanyInviteResponse>.Fail(
                "Iba Owner/Admin môže pozývať.",
                StatusCodes.Status403Forbidden,
                ErrorCodes.Forbidden);

        var email = NormalizeEmail(request.Email);
        if (email is null)
            return ServiceResult<CompanyInviteResponse>.BadRequest("E-mail je povinný.", ErrorCodes.BadRequest);

        var role = string.IsNullOrWhiteSpace(request.Role) ? CompanyRoles.Member : request.Role.Trim();
        if (!CompanyRoles.IsValid(role) || role == CompanyRoles.Owner)
            return ServiceResult<CompanyInviteResponse>.BadRequest(
                "Povolené role: Admin, Member.",
                ErrorCodes.BadRequest);

        var company = await db.CompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (company is null)
            return ServiceResult<CompanyInviteResponse>.NotFound("Company not found.", ErrorCodes.NotFound);

        var existingUser = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == email, ct);
        if (existingUser is not null)
        {
            var already = await db.CompanyMemberships.AsNoTracking()
                .AnyAsync(m => m.UserId == existingUser.Id && m.CompanyId == companyId, ct);
            if (already)
                return ServiceResult<CompanyInviteResponse>.Conflict(
                    "Používateľ už je členom firmy.",
                    ErrorCodes.Conflict);
        }

        await db.CompanyInvites
            .Where(i => i.CompanyId == companyId && i.Email == email && i.AcceptedAt == null)
            .ExecuteDeleteAsync(ct);

        var invite = new CompanyInvite
        {
            CompanyId = companyId,
            InvitedByUserId = invitedByUserId,
            Email = email,
            Role = role,
            Token = GenerateToken(),
            ExpiresAt = DateTime.UtcNow.Add(InviteTtl),
        };
        db.CompanyInvites.Add(invite);
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            AuditAction.CompanyInviteSent,
            "CompanyInvite",
            invite.Id,
            email,
            $"Pozvánka odoslaná ({role}).",
            companyId,
            new { email, role },
            ct);

        await audit.WriteAsync(
            AuditAction.MembershipGranted,
            "CompanyInvite",
            invite.Id,
            email,
            "Membership grant pending accept.",
            companyId,
            new { email, role, status = "invited" },
            ct);

        var inviter = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == invitedByUserId, ct);
        var inviterName = string.Join(
            " ",
            new[] { inviter?.FirstName, inviter?.LastName }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (string.IsNullOrWhiteSpace(inviterName))
            inviterName = inviter?.Email ?? "Tím";

        var baseUrl = emailOptions.Value.PublicAppBaseUrl?.Trim().TrimEnd('/') ?? "http://localhost:3000";
        var acceptUrl = $"{baseUrl}/sk/invite/{invite.Token}";
        var (html, text, subject) = EmailTemplates.CompanyInvite(company.Name, role, acceptUrl, inviterName);

        if (emailSender.IsConfigured)
        {
            await emailSender.SendAsync(
                new OutboundEmail(
                    email,
                    subject,
                    html,
                    text,
                    FromAddressOverride: emailOptions.Value.FromAddress,
                    FromNameOverride: emailOptions.Value.FromName),
                ct);
        }

        return ServiceResult<CompanyInviteResponse>.Created(ToResponse(invite));
    }

    public async Task<ServiceResult<CompanyInvitePreviewResponse>> PreviewAsync(
        string token,
        CancellationToken ct = default)
    {
        var invite = await FindInviteAsync(token, ct);
        if (invite is null)
            return ServiceResult<CompanyInvitePreviewResponse>.NotFound(
                "Pozvánka neexistuje.",
                ErrorCodes.NotFound);

        var company = await db.CompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == invite.CompanyId, ct);
        var userExists = await db.Users.AsNoTracking()
            .AnyAsync(u => u.Email == invite.Email, ct);

        return ServiceResult<CompanyInvitePreviewResponse>.Ok(new CompanyInvitePreviewResponse(
            company?.Name ?? "Firma",
            invite.Email,
            invite.Role,
            invite.ExpiresAt,
            invite.ExpiresAt <= DateTime.UtcNow,
            invite.AcceptedAt is not null,
            userExists));
    }

    public async Task<ServiceResult<AuthResponse>> AcceptAsync(
        string? currentUserIdRaw,
        AcceptCompanyInviteRequest request,
        CancellationToken ct = default)
    {
        var invite = await FindInviteAsync(request.Token, ct);
        if (invite is null)
            return ServiceResult<AuthResponse>.NotFound("Pozvánka neexistuje.", ErrorCodes.NotFound);

        if (invite.AcceptedAt is not null)
            return ServiceResult<AuthResponse>.BadRequest("Pozvánka už bola použitá.", ErrorCodes.BadRequest);

        if (invite.ExpiresAt <= DateTime.UtcNow)
            return ServiceResult<AuthResponse>.BadRequest("Pozvánka vypršala.", ErrorCodes.BadRequest);

        AppUser? user = null;
        if (Guid.TryParse(currentUserIdRaw, out var currentUserId))
            user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUserId, ct);

        if (user is null)
            user = await db.Users.FirstOrDefaultAsync(u => u.Email == invite.Email, ct);

        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            {
                return ServiceResult<AuthResponse>.BadRequest(
                    "Pre nový účet je potrebné heslo (min. 8 znakov).",
                    ErrorCodes.BadRequest);
            }

            user = new AppUser
            {
                Email = invite.Email,
                FirstName = string.IsNullOrWhiteSpace(request.FirstName) ? null : request.FirstName.Trim(),
                LastName = string.IsNullOrWhiteSpace(request.LastName) ? null : request.LastName.Trim(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            };
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
        }
        else if (!string.Equals(user.Email, invite.Email, StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<AuthResponse>.Fail(
                "Prihlásený účet nezodpovedá e-mailu pozvánky.",
                StatusCodes.Status403Forbidden,
                ErrorCodes.Forbidden);
        }

        var exists = await db.CompanyMemberships.AsNoTracking()
            .AnyAsync(m => m.UserId == user.Id && m.CompanyId == invite.CompanyId, ct);
        if (!exists)
        {
            db.CompanyMemberships.Add(new CompanyMembership
            {
                UserId = user.Id,
                CompanyId = invite.CompanyId,
                Role = invite.Role,
            });
        }

        invite.AcceptedAt = DateTime.UtcNow;
        invite.AcceptedByUserId = user.Id;
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            AuditAction.CompanyInviteAccepted,
            "CompanyInvite",
            invite.Id,
            invite.Email,
            "Pozvánka prijatá.",
            invite.CompanyId,
            new { userId = user.Id, invite.Role },
            ct);

        await audit.WriteAsync(
            AuditAction.MembershipGranted,
            "CompanyMembership",
            user.Id,
            invite.Email,
            $"Membership granted ({invite.Role}).",
            invite.CompanyId,
            new { userId = user.Id, role = invite.Role },
            ct);

        var (token, expires) = tokens.CreateToken(user, invite.CompanyId);
        return ServiceResult<AuthResponse>.Ok(new AuthResponse(
            token,
            expires,
            UserMapper.ToResponse(user, adminAccess.IsAdminEmail(user.Email)),
            invite.CompanyId));
    }

    public async Task<ServiceResult> RevokeAsync(Guid inviteId, CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        if (!await IsAdminOrOwnerAsync(companyId, ct))
            return ServiceResult.Fail(
                "Iba Owner/Admin môže zrušiť pozvánku.",
                StatusCodes.Status403Forbidden,
                ErrorCodes.Forbidden);

        var invite = await db.CompanyInvites
            .FirstOrDefaultAsync(i => i.Id == inviteId && i.CompanyId == companyId, ct);
        if (invite is null)
            return ServiceResult.NotFound("Pozvánka neexistuje.", ErrorCodes.NotFound);

        db.CompanyInvites.Remove(invite);
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            AuditAction.MembershipRevoked,
            "CompanyInvite",
            inviteId,
            invite.Email,
            "Pozvánka zrušená.",
            companyId,
            new { invite.Email },
            ct);

        return ServiceResult.Ok(StatusCodes.Status204NoContent);
    }

    private async Task<bool> IsAdminOrOwnerAsync(Guid companyId, CancellationToken ct)
    {
        var (userId, _) = await tenant.GetAsync(ct);
        var role = await db.CompanyMemberships.AsNoTracking()
            .Where(m => m.UserId == userId && m.CompanyId == companyId)
            .Select(m => m.Role)
            .FirstOrDefaultAsync(ct);
        if (role is CompanyRoles.Owner or CompanyRoles.Admin)
            return true;

        return await db.CompanySettings.AsNoTracking()
            .AnyAsync(c => c.Id == companyId && c.UserId == userId, ct);
    }

    private async Task<CompanyInvite?> FindInviteAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;
        return await db.CompanyInvites
            .FirstOrDefaultAsync(i => i.Token == token.Trim(), ct);
    }

    private static CompanyInviteResponse ToResponse(CompanyInvite invite) =>
        new(
            invite.Id,
            invite.Email,
            invite.Role,
            invite.CreatedAt,
            invite.ExpiresAt,
            invite.AcceptedAt,
            $"/invite/{invite.Token}");

    private static string? NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static string GenerateToken()
    {
        Span<byte> bytes = stackalloc byte[24];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
