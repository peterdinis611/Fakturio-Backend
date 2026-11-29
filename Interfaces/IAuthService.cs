using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IAuthService
{
    Task<ServiceResult<AuthResponse>> RegisterAsync(
        RegisterRequest request,
        CancellationToken ct = default);

    Task<ServiceResult<AuthResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken ct = default);

    Task<UserResponse?> GetMeAsync(Guid userId, CancellationToken ct = default);

    Task<ServiceResult<HubTokenResponse>> CreateHubTokenAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<ServiceResult<IReadOnlyList<CompanyMembershipResponse>>> ListCompaniesAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<ServiceResult<AuthResponse>> SwitchCompanyAsync(
        Guid userId,
        Guid companyId,
        CancellationToken ct = default);
}
