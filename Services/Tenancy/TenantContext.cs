using System.Collections.Concurrent;
using System.Security.Claims;
using Fakturio.Api.Data;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Auth;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Tenancy;

public sealed class TenantContext(
    ICurrentActorAccessor actors,
    IHttpContextAccessor http,
    AppDbContext db) : ITenantContext
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> CompanyCreateGates = new();

    private Guid? _userId;
    private Guid? _companyId;

    public async Task<Guid> GetUserIdAsync(CancellationToken ct = default)
    {
        if (_userId is { } cached)
            return cached;

        var actor = await actors.GetAsync(ct);
        if (actor.UserId is null || actor.UserId == Guid.Empty)
            throw new UnauthorizedAccessException("Authentication required.");

        _userId = actor.UserId.Value;
        return _userId.Value;
    }

    public async Task<Guid> GetCompanyIdAsync(CancellationToken ct = default)
    {
        if (_companyId is { } cached)
            return cached;

        var userId = await GetUserIdAsync(ct);

        // Prefer JWT company_id when present and membership is valid.
        var claimRaw = http.HttpContext?.User.FindFirstValue(JwtTokenService.CompanyIdClaimType);
        if (Guid.TryParse(claimRaw, out var claimedCompanyId) && claimedCompanyId != Guid.Empty)
        {
            var member = await db.CompanyMemberships.AsNoTracking()
                .AnyAsync(m => m.UserId == userId && m.CompanyId == claimedCompanyId, ct);
            if (member)
            {
                _companyId = claimedCompanyId;
                return _companyId.Value;
            }
        }

        // Fallback: owned company, else first membership, else create.
        var owned = await db.CompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
        if (owned is not null)
        {
            await EnsureMembershipAsync(userId, owned.Id, CompanyRoles.Owner, ct);
            _companyId = owned.Id;
            return _companyId.Value;
        }

        var membership = await db.CompanyMemberships.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.CreatedAt)
            .Select(m => m.CompanyId)
            .FirstOrDefaultAsync(ct);
        if (membership != Guid.Empty)
        {
            _companyId = membership;
            return _companyId.Value;
        }

        var gate = CompanyCreateGates.GetOrAdd(userId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            owned = await db.CompanySettings.AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == userId, ct);
            if (owned is not null)
            {
                await EnsureMembershipAsync(userId, owned.Id, CompanyRoles.Owner, ct);
                _companyId = owned.Id;
                return _companyId.Value;
            }

            var company = new CompanySettings
            {
                UserId = userId,
                Name = string.Empty,
                DefaultDueDays = 14,
                DefaultVatRate = 23m,
                DefaultCurrency = "EUR",
                DefaultPaymentMethod = "bank_transfer",
                Country = "SK",
                IsVatPayer = true,
            };

            db.CompanySettings.Add(company);
            db.CompanyMemberships.Add(new CompanyMembership
            {
                UserId = userId,
                CompanyId = company.Id,
                Role = CompanyRoles.Owner,
            });

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                owned = await db.CompanySettings.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.UserId == userId, ct)
                    ?? throw new InvalidOperationException(
                        $"CompanySettings missing after unique conflict for user {userId}.");

                await EnsureMembershipAsync(userId, owned.Id, CompanyRoles.Owner, ct);
                _companyId = owned.Id;
                return _companyId.Value;
            }

            _companyId = company.Id;
            return _companyId.Value;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<(Guid UserId, Guid CompanyId)> GetAsync(CancellationToken ct = default)
    {
        var userId = await GetUserIdAsync(ct);
        var companyId = await GetCompanyIdAsync(ct);
        return (userId, companyId);
    }

    private async Task EnsureMembershipAsync(
        Guid userId,
        Guid companyId,
        string role,
        CancellationToken ct)
    {
        var exists = await db.CompanyMemberships.AsNoTracking()
            .AnyAsync(m => m.UserId == userId && m.CompanyId == companyId, ct);
        if (exists)
            return;

        db.CompanyMemberships.Add(new CompanyMembership
        {
            UserId = userId,
            CompanyId = companyId,
            Role = role,
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
        }
    }
}

public static class TenantQueryExtensions
{
    public static IQueryable<T> ForCompany<T>(this IQueryable<T> query, Guid companyId)
        where T : class, ICompanyOwned =>
        query.Where(e => e.CompanyId == companyId);
}
