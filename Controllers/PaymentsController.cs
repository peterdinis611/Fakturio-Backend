using Fakturio.Api.Dtos;
using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Controllers;

[Route("api/payments")]
public sealed class PaymentsController(IPaymentLedgerService payments) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<InvoicePaymentResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<InvoicePaymentResponse>>> Unallocated(
        CancellationToken ct)
        => Ok(await payments.ListUnallocatedAsync(ct));

    [HttpPost("{id:guid}/allocate")]
    [ProducesResponseType(typeof(RecordPaymentResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<RecordPaymentResponse>> Allocate(
        Guid id,
        [FromBody] AllocatePaymentRequest request,
        CancellationToken ct)
        => (await payments.AllocateAsync(id, request, ct)).ToActionResult(this);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
        => (await payments.DeleteAsync(id, ct)).ToActionResult(this);
}
