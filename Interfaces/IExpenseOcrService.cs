using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IExpenseOcrService
{
    Task<ServiceResult<ExpenseOcrResponse>> ParseAsync(
        Stream file,
        string fileName,
        string contentType,
        CancellationToken ct = default);
}
