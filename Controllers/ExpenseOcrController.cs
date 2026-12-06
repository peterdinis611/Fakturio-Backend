using Fakturio.Api.Dtos;
using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Controllers;

[Route("api/expenses/ocr")]
public sealed class ExpenseOcrController(IExpenseOcrService ocr) : ApiControllerBase
{
    /// <summary>Parse a receipt/invoice scan into structured expense suggestions.</summary>
    [HttpPost]
    [RequestSizeLimit(8 * 1024 * 1024)]
    [ProducesResponseType(typeof(ExpenseOcrResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExpenseOcrResponse>> Parse(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { code = "bad_request", title = "File is required." });

        await using var stream = file.OpenReadStream();
        var result = await ocr.ParseAsync(stream, file.FileName, file.ContentType, ct);
        return result.ToActionResult(this);
    }
}
