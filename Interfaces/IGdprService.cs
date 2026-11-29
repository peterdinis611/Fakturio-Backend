using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IGdprService
{
    Task<ServiceResult<ExportFile>> ExportMyDataAsync(CancellationToken ct = default);

    /// <summary>Deletes the user account. Wipes companies only where the user is Owner.</summary>
    Task<ServiceResult> DeleteMyAccountAsync(
        DeleteAccountRequest request,
        CancellationToken ct = default);

    /// <summary>Leave the current company (Member/Admin, or Owner if another Owner exists).</summary>
    Task<ServiceResult> LeaveCompanyAsync(
        LeaveCompanyRequest request,
        CancellationToken ct = default);

    /// <summary>Owner-only: erase current company data; keep the user account.</summary>
    Task<ServiceResult> EraseCompanyAsync(
        EraseCompanyRequest request,
        CancellationToken ct = default);
}
