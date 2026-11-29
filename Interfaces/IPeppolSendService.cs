using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IPeppolSendService
{
    Task<ServiceResult<PeppolSendResponse>> SendAsync(
        PeppolSendRequest request,
        CancellationToken ct = default);
}
