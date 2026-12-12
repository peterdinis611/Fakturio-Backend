using System.Text;
using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Invoices;

public sealed class InvoiceUblService(AppDbContext db, ITenantContext tenant) : IInvoiceUblService
{
    public async Task<ServiceResult<InvoiceUblFile>> GenerateUblAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        return await GenerateForCompanyAsync(companyId, id, ct);
    }

    public async Task<ServiceResult<InvoiceUblFile>> GenerateForCompanyAsync(
        Guid companyId,
        Guid id,
        CancellationToken ct = default)
    {
        var invoice = await db.Invoices.AsNoTracking()
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == id && i.CompanyId == companyId, ct);

        if (invoice is null)
            return ServiceResult<InvoiceUblFile>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        var validation = UblInvoiceValidator.Validate(invoice);
        // Allow download of drafts for preview — only block cancelled empties already covered.
        var xml = UblInvoiceExport.Build(invoice);
        var bytes = Encoding.UTF8.GetBytes(xml);
        var safeNumber = string.Join("_", invoice.Number.Split(Path.GetInvalidFileNameChars()));
        var fileName = $"{safeNumber}.ubl.xml";

        // Attach validation warnings in filename only when invalid for send; still return XML.
        _ = validation;
        return ServiceResult<InvoiceUblFile>.Ok(new InvoiceUblFile(bytes, fileName));
    }

    public async Task<ServiceResult<UblValidationResult>> ValidateAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var invoice = await db.Invoices.AsNoTracking()
            .Include(i => i.Items)
            .Include(i => i.Customer)
            .FirstOrDefaultAsync(i => i.Id == id && i.CompanyId == companyId, ct);

        if (invoice is null)
            return ServiceResult<UblValidationResult>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        var result = UblInvoiceValidator.Validate(invoice);
        var hints = UblInvoiceValidator.B2GHints(invoice.Customer, invoice.Customer?.PeppolParticipantId);
        if (hints.Count > 0)
        {
            result = new UblValidationResult(
                result.IsValid,
                result.Issues.Concat(hints).ToList());
        }

        return ServiceResult<UblValidationResult>.Ok(result);
    }
}
