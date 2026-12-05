using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IBankDirectoryService
{
    Task<ServiceResult<BankCodeLookupResponse>> LookupAsync(
        string code,
        string? country = "SK",
        CancellationToken ct = default);

    Task<ServiceResult<BankCodeListResponse>> ListAsync(
        string? country = "SK",
        CancellationToken ct = default);

    Task<(bool Found, string? Name, string? Bic)> ResolveAsync(
        string country,
        string bankCode,
        CancellationToken ct = default);
}
