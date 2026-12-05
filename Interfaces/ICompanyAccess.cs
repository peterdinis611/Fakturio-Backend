using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public enum CompanyPermission
{
    WriteDocuments,
    DeleteDocuments,
    ManageCompany,
    LockPeriod,
    UnlockPeriod,
}

public interface ICompanyAccess
{
    /// <summary>Null when the current member may perform the action.</summary>
    Task<ServiceResult?> RequireAsync(CompanyPermission permission, CancellationToken ct = default);
}
