using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface ICompanyInviteService
{
    Task<ServiceResult<IReadOnlyList<CompanyInviteResponse>>> ListAsync(CancellationToken ct = default);

    Task<ServiceResult<CompanyInviteResponse>> CreateAsync(
        Guid invitedByUserId,
        CreateCompanyInviteRequest request,
        CancellationToken ct = default);

    Task<ServiceResult<CompanyInvitePreviewResponse>> PreviewAsync(
        string token,
        CancellationToken ct = default);

    Task<ServiceResult<AuthResponse>> AcceptAsync(
        string? currentUserId,
        AcceptCompanyInviteRequest request,
        CancellationToken ct = default);

    Task<ServiceResult> RevokeAsync(Guid inviteId, CancellationToken ct = default);
}
