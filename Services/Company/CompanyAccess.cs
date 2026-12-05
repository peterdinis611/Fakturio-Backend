using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Company;

public sealed class CompanyAccess(AppDbContext db, ITenantContext tenant) : ICompanyAccess
{
    public async Task<ServiceResult?> RequireAsync(CompanyPermission permission, CancellationToken ct = default)
    {
        var (userId, companyId) = await tenant.GetAsync(ct);
        var role = await db.CompanyMemberships.AsNoTracking()
            .Where(m => m.UserId == userId && m.CompanyId == companyId)
            .Select(m => m.Role)
            .FirstOrDefaultAsync(ct);

        if (role is null)
        {
            var billingOwner = await db.CompanySettings.AsNoTracking()
                .AnyAsync(c => c.Id == companyId && c.UserId == userId, ct);
            if (billingOwner)
                role = CompanyRoles.Owner;
        }

        if (role is null)
        {
            return ServiceResult.Fail(
                "Nemáš prístup k tejto firme.",
                StatusCodes.Status403Forbidden,
                ErrorCodes.Forbidden);
        }

        var allowed = permission switch
        {
            CompanyPermission.WriteDocuments => role is CompanyRoles.Owner or CompanyRoles.Admin or CompanyRoles.Member,
            CompanyPermission.DeleteDocuments or CompanyPermission.ManageCompany or CompanyPermission.LockPeriod
                => role is CompanyRoles.Owner or CompanyRoles.Admin,
            CompanyPermission.UnlockPeriod => role == CompanyRoles.Owner,
            _ => false,
        };

        if (allowed)
            return null;

        return ServiceResult.Fail(
            DeniedMessage(permission),
            StatusCodes.Status403Forbidden,
            ErrorCodes.Forbidden);
    }

    private static string DeniedMessage(CompanyPermission permission) => permission switch
    {
        CompanyPermission.DeleteDocuments => "Mazanie dokladov môže len Admin alebo Owner.",
        CompanyPermission.ManageCompany => "Nastavenia firmy môže meniť len Admin alebo Owner.",
        CompanyPermission.LockPeriod => "Obdobie môže uzamknúť len Admin alebo Owner.",
        CompanyPermission.UnlockPeriod => "Obdobie môže odomknúť len Owner.",
        _ => "Na túto akciu nemáš oprávnenie.",
    };
}
