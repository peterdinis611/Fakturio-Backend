using Fakturio.Api.Caching;
using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Mapping;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Company;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Payments;

public sealed class PaymentLedgerService(
    AppDbContext db,
    ITenantContext tenant,
    ICompanyAccess access,
    IAuditLogService audit,
    ICacheInvalidator cache,
    IFxRateService fx) : IPaymentLedgerService
{
    private const decimal Tolerance = 0.005m;

    public async Task<ServiceResult<RecordPaymentResponse>> RecordAsync(
        Guid invoiceId,
        RecordPaymentRequest request,
        CancellationToken ct = default)
    {
        if (await access.RequireAsync(CompanyPermission.WriteDocuments, ct) is { } denied)
            return Fail<RecordPaymentResponse>(denied);

        if (request.Amount is <= 0)
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                "Payment amount must be greater than zero.",
                ErrorCodes.BadRequest);

        var companyId = await tenant.GetCompanyIdAsync(ct);

        if (!string.IsNullOrWhiteSpace(request.ExternalRef))
        {
            var existing = await db.InvoicePayments.AsNoTracking()
                .Include(p => p.Invoice)
                .FirstOrDefaultAsync(
                    p => p.CompanyId == companyId && p.ExternalRef == request.ExternalRef,
                    ct);
            if (existing is not null)
                return ServiceResult<RecordPaymentResponse>.Ok(await ReplayAsync(existing, companyId, ct));
        }

        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.CompanyId == companyId, ct);
        if (invoice is null)
            return ServiceResult<RecordPaymentResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        if (invoice.Flow != DocumentFlow.Issued)
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                "Payments can only be recorded on issued-flow documents.",
                ErrorCodes.InvalidDocumentType);

        if (invoice.DocumentType is InvoiceDocumentType.Quote
            or InvoiceDocumentType.DeliveryNote
            or InvoiceDocumentType.SalesOrder)
        {
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                "Quotes, delivery notes and orders are not settled directly. Convert them to an invoice first.",
                ErrorCodes.InvalidDocumentType);
        }

        if (invoice.Status is InvoiceStatus.Cancelled)
            return ServiceResult<RecordPaymentResponse>.Conflict(
                "Cancelled invoices cannot be marked as paid.",
                ErrorCodes.Cancelled);

        if (invoice.Status is InvoiceStatus.Draft)
            return ServiceResult<RecordPaymentResponse>.Conflict(
                "Draft invoices must be issued before payment.",
                ErrorCodes.Draft);

        var open = Open(invoice);
        if (open <= Tolerance)
            return ServiceResult<RecordPaymentResponse>.Conflict(
                "Invoice is already fully paid.",
                ErrorCodes.NothingToPay);

        var paidAt = request.PaidAt ?? DateOnly.FromDateTime(DateTime.UtcNow);
        if (paidAt < invoice.IssueDate)
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                "Paid date cannot be before issue date.",
                ErrorCodes.InvalidPaidAt);

        if (await PeriodClosedAsync(companyId, paidAt, ct) is { } period)
            return Fail<RecordPaymentResponse>(period);

        var requested = request.Amount ?? open;
        requested = Money(requested);
        if (requested <= Tolerance)
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                "Payment amount must be greater than zero.",
                ErrorCodes.BadRequest);

        var applied = Money(Math.Min(requested, open));
        var excess = Money(requested - applied);
        if (excess <= Tolerance)
            excess = 0;

        var (payRate, issueRate, diff, warning) = await ResolveFxAsync(
            invoice, applied, paidAt, ct);

        var source = NormalizeSource(request.Source);
        var payment = new InvoicePayment
        {
            CompanyId = companyId,
            InvoiceId = invoice.Id,
            Amount = applied,
            Currency = invoice.Currency,
            PaidAt = paidAt,
            VariableSymbol = request.VariableSymbol ?? invoice.VariableSymbol,
            Counterparty = Trim(request.Counterparty),
            Note = Trim(request.Note),
            Source = source,
            ExternalRef = Trim(request.ExternalRef),
            UnitsPerEur = payRate,
            IssueUnitsPerEur = issueRate,
            FxDifferenceEur = diff,
        };
        db.InvoicePayments.Add(payment);

        invoice.AmountPaid = Money(invoice.AmountPaid + applied);
        if (issueRate is not null)
            invoice.IssueFxRate ??= issueRate;
        if (diff is not null)
            invoice.FxDifferenceEur = Money(invoice.FxDifferenceEur + diff.Value);

        InvoicePayment? overpayment = null;
        if (excess > Tolerance)
        {
            overpayment = new InvoicePayment
            {
                CompanyId = companyId,
                InvoiceId = null,
                Amount = excess,
                Currency = invoice.Currency,
                PaidAt = paidAt,
                VariableSymbol = payment.VariableSymbol,
                Counterparty = payment.Counterparty,
                Note = string.IsNullOrWhiteSpace(payment.Note)
                    ? $"Preplatok k {invoice.Number}"
                    : payment.Note,
                Source = "overpayment",
                SourcePaymentId = payment.Id,
                UnitsPerEur = payRate,
            };
            db.InvoicePayments.Add(overpayment);
        }

        var settled = Open(invoice) <= Tolerance;
        if (settled)
        {
            invoice.Status = InvoiceStatus.Paid;
            invoice.PaidAt = paidAt;
        }

        invoice.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await cache.InvalidateReportsAsync(companyId, ct);

        await audit.WriteAsync(
            AuditAction.PaymentRecorded,
            "InvoicePayment",
            payment.Id,
            invoice.Number,
            settled
                ? $"Platba {applied:0.00} {invoice.Currency} uhradila {invoice.Number}."
                : $"Čiastková platba {applied:0.00} {invoice.Currency} na {invoice.Number}, zostáva {Open(invoice):0.00}.",
            companyId,
            new
            {
                invoiceId = invoice.Id,
                applied,
                excess,
                paidAt = paidAt.ToString("yyyy-MM-dd"),
                fxDifferenceEur = diff,
            },
            ct);

        if (settled)
        {
            await audit.WriteAsync(
                AuditAction.Paid,
                "Invoice",
                invoice.Id,
                invoice.Number,
                $"{InvoiceMapper.DocumentTypeLabel(invoice.DocumentType)} {invoice.Number} označená ako zaplatená ({paidAt:yyyy-MM-dd}).",
                companyId,
                new { paidAt = paidAt.ToString("yyyy-MM-dd"), amountPaid = invoice.AmountPaid },
                ct);
        }

        return ServiceResult<RecordPaymentResponse>.Ok(new RecordPaymentResponse(
            ToResponse(payment, invoice.Number),
            overpayment is null ? null : ToResponse(overpayment, null),
            InvoiceMapper.ToStatusResponse(invoice),
            Open(invoice),
            warning));
    }

    public async Task<IReadOnlyList<InvoicePaymentResponse>> ListForInvoiceAsync(
        Guid invoiceId,
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var rows = await db.InvoicePayments.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.InvoiceId == invoiceId)
            .OrderBy(p => p.PaidAt)
            .ThenBy(p => p.CreatedAt)
            .ToListAsync(ct);
        var number = await db.Invoices.AsNoTracking()
            .Where(i => i.Id == invoiceId && i.CompanyId == companyId)
            .Select(i => i.Number)
            .FirstOrDefaultAsync(ct);
        return rows.Select(p => ToResponse(p, number)).ToList();
    }

    public async Task<IReadOnlyList<InvoicePaymentResponse>> ListUnallocatedAsync(CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var rows = await db.InvoicePayments.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.InvoiceId == null)
            .OrderByDescending(p => p.PaidAt)
            .ThenByDescending(p => p.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(p => ToResponse(p, null)).ToList();
    }

    public async Task<IReadOnlyList<InvoicePaymentResponse>> ListFxPendingAsync(CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var rows = await db.InvoicePayments.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.Currency != "EUR")
            .Where(p => p.UnitsPerEur == null || (p.InvoiceId != null && p.IssueUnitsPerEur == null))
            .OrderBy(p => p.PaidAt)
            .ThenBy(p => p.CreatedAt)
            .ToListAsync(ct);
        var invoiceIds = rows.Where(p => p.InvoiceId != null).Select(p => p.InvoiceId!.Value).Distinct().ToList();
        var numbers = await db.Invoices.AsNoTracking()
            .Where(i => invoiceIds.Contains(i.Id))
            .Select(i => new { i.Id, i.Number })
            .ToDictionaryAsync(i => i.Id, i => i.Number, ct);
        return rows
            .Select(p => ToResponse(
                p,
                p.InvoiceId is { } id && numbers.TryGetValue(id, out var number) ? number : null))
            .ToList();
    }

    public async Task<ServiceResult<RefreshFxResponse>> RefreshFxAsync(Guid paymentId, CancellationToken ct = default)
    {
        if (await access.RequireAsync(CompanyPermission.WriteDocuments, ct) is { } denied)
            return Fail<RefreshFxResponse>(denied);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var payment = await db.InvoicePayments
            .Include(p => p.Invoice)
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.CompanyId == companyId, ct);
        if (payment is null)
            return ServiceResult<RefreshFxResponse>.NotFound("Payment not found.", ErrorCodes.PaymentNotFound);

        var currency = (payment.Currency ?? "EUR").Trim().ToUpperInvariant();
        string? warning = null;
        if (currency == "EUR")
        {
            ApplyRates(payment, 1m, payment.InvoiceId is null ? null : 1m, payment.InvoiceId is null ? null : 0m);
        }
        else
        {
            var payRate = await UnitsPerEurAsync(payment.PaidAt, currency, ct);
            decimal? issueRate = payment.IssueUnitsPerEur;
            decimal? diff = null;
            if (payment.Invoice is { } invoice)
            {
                issueRate = invoice.IssueFxRate ?? payment.IssueUnitsPerEur
                    ?? await UnitsPerEurAsync(invoice.IssueDate, currency, ct);
                diff = FxDifference.InEur(payment.Amount, issueRate, payRate);
                if (issueRate is not null)
                    invoice.IssueFxRate ??= issueRate;
            }

            ApplyRates(payment, payRate, issueRate, diff);
            if (payRate is null || (payment.InvoiceId is not null && issueRate is null))
                warning = "Kurz sa nepodarilo načítať. Platba ostáva bez kurzového rozdielu.";
        }

        if (payment.Invoice is not null)
            payment.Invoice.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await cache.InvalidateReportsAsync(companyId, ct);

        return ServiceResult<RefreshFxResponse>.Ok(new RefreshFxResponse(
            ToResponse(payment, payment.Invoice?.Number),
            warning));
    }

    private static void ApplyRates(InvoicePayment payment, decimal? payRate, decimal? issueRate, decimal? diff)
    {
        var previous = payment.FxDifferenceEur ?? 0m;
        payment.UnitsPerEur = payRate;
        if (payment.InvoiceId is not null)
        {
            payment.IssueUnitsPerEur = issueRate;
            payment.FxDifferenceEur = diff;
            if (payment.Invoice is not null && diff is not null)
                payment.Invoice.FxDifferenceEur = Money(payment.Invoice.FxDifferenceEur - previous + diff.Value);
            else if (payment.Invoice is not null && previous != 0m && diff is null)
                payment.Invoice.FxDifferenceEur = Money(payment.Invoice.FxDifferenceEur - previous);
        }
    }

    public async Task<ServiceResult<RecordPaymentResponse>> AllocateAsync(
        Guid paymentId,
        AllocatePaymentRequest request,
        CancellationToken ct = default)
    {
        if (await access.RequireAsync(CompanyPermission.WriteDocuments, ct) is { } denied)
            return Fail<RecordPaymentResponse>(denied);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var credit = await db.InvoicePayments
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.CompanyId == companyId, ct);
        if (credit is null)
            return ServiceResult<RecordPaymentResponse>.NotFound("Payment not found.", ErrorCodes.PaymentNotFound);

        if (credit.InvoiceId is not null)
            return ServiceResult<RecordPaymentResponse>.Conflict(
                "Payment is already allocated to an invoice.",
                ErrorCodes.Conflict);

        if (await PeriodClosedAsync(companyId, credit.PaidAt, ct) is { } period)
            return Fail<RecordPaymentResponse>(period);

        var invoice = await db.Invoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.CompanyId == companyId, ct);
        if (invoice is null)
            return ServiceResult<RecordPaymentResponse>.NotFound("Invoice not found.", ErrorCodes.InvoiceNotFound);

        if (!string.Equals(invoice.Currency, credit.Currency, StringComparison.OrdinalIgnoreCase))
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                $"Currency differs (credit {credit.Currency} vs invoice {invoice.Currency}).",
                ErrorCodes.BadRequest);

        var requested = request.Amount ?? credit.Amount;
        if (requested <= Tolerance)
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                "Payment amount must be greater than zero.",
                ErrorCodes.BadRequest);
        if (requested > credit.Amount + Tolerance)
            return ServiceResult<RecordPaymentResponse>.BadRequest(
                "Amount exceeds the unallocated credit.",
                ErrorCodes.BadRequest);

        var recorded = await RecordAsync(
            request.InvoiceId,
            new RecordPaymentRequest(
                Money(requested),
                credit.PaidAt,
                credit.VariableSymbol,
                credit.Note,
                credit.Counterparty,
                "allocation",
                null),
            ct);
        if (!recorded.Success || recorded.Data is null)
            return recorded;

        var used = recorded.Data.Payment.Amount + (recorded.Data.Overpayment?.Amount ?? 0);
        credit.Amount = Money(credit.Amount - used);
        if (credit.Amount <= Tolerance)
            db.InvoicePayments.Remove(credit);
        await db.SaveChangesAsync(ct);
        return recorded;
    }

    public async Task<ServiceResult> DeleteAsync(Guid paymentId, CancellationToken ct = default)
    {
        if (await access.RequireAsync(CompanyPermission.DeleteDocuments, ct) is { } denied)
            return denied;

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var payment = await db.InvoicePayments
            .Include(p => p.Invoice)
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.CompanyId == companyId, ct);
        if (payment is null)
            return ServiceResult.NotFound("Payment not found.", ErrorCodes.PaymentNotFound);

        if (await PeriodClosedAsync(companyId, payment.PaidAt, ct) is { } period)
            return period;

        var invoice = payment.Invoice;
        if (invoice is not null && payment.InvoiceId is not null)
        {
            invoice.AmountPaid = Money(Math.Max(0, invoice.AmountPaid - payment.Amount));
            if (payment.FxDifferenceEur is not null)
                invoice.FxDifferenceEur = Money(invoice.FxDifferenceEur - payment.FxDifferenceEur.Value);

            if (invoice.Status == InvoiceStatus.Paid && Open(invoice) > Tolerance)
            {
                invoice.Status = invoice.DueDate < DateOnly.FromDateTime(DateTime.UtcNow)
                    ? InvoiceStatus.Overdue
                    : InvoiceStatus.Issued;
                invoice.PaidAt = null;
            }

            invoice.UpdatedAt = DateTime.UtcNow;
        }

        db.InvoicePayments.Remove(payment);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateReportsAsync(companyId, ct);

        await audit.WriteAsync(
            AuditAction.PaymentDeleted,
            "InvoicePayment",
            payment.Id,
            invoice?.Number,
            $"Platba {payment.Amount:0.00} {payment.Currency} zmazaná.",
            companyId,
            new { payment.InvoiceId, payment.Amount, payment.PaidAt },
            ct);

        return ServiceResult.Ok(StatusCodes.Status204NoContent);
    }

    private async Task<RecordPaymentResponse> ReplayAsync(
        InvoicePayment existing,
        Guid companyId,
        CancellationToken ct)
    {
        var invoice = existing.Invoice
            ?? (existing.InvoiceId is { } id
                ? await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id && i.CompanyId == companyId, ct)
                : null);
        var status = invoice is null
            ? new InvoiceStatusResponse(Guid.Empty, "", InvoiceDocumentType.Invoice, InvoiceStatus.Issued, null, null, null, 0, 0)
            : InvoiceMapper.ToStatusResponse(invoice);
        return new RecordPaymentResponse(
            ToResponse(existing, invoice?.Number),
            null,
            status,
            invoice is null ? 0 : Open(invoice),
            null);
    }

    private async Task<ServiceResult?> PeriodClosedAsync(Guid companyId, DateOnly date, CancellationToken ct)
    {
        var locked = await db.CompanySettings.AsNoTracking()
            .Where(c => c.Id == companyId)
            .Select(c => c.BooksLockedThrough)
            .FirstOrDefaultAsync(ct);
        if (!AccountingPeriod.IsClosed(locked, date))
            return null;

        return ServiceResult.Conflict(
            $"Účtovné obdobie je uzamknuté do {locked:yyyy-MM-dd}. Platbu v tomto období nie je možné zaúčtovať.",
            ErrorCodes.PeriodLocked);
    }

    private async Task<(decimal? PayRate, decimal? IssueRate, decimal? Diff, string? Warning)> ResolveFxAsync(
        Invoice invoice,
        decimal applied,
        DateOnly paidAt,
        CancellationToken ct)
    {
        var currency = (invoice.Currency ?? "EUR").Trim().ToUpperInvariant();
        if (currency == "EUR")
            return (1m, 1m, 0m, null);

        var payRate = await UnitsPerEurAsync(paidAt, currency, ct);
        var issueRate = invoice.IssueFxRate ?? await UnitsPerEurAsync(invoice.IssueDate, currency, ct);
        var diff = FxDifference.InEur(applied, issueRate, payRate);
        var warning = payRate is null || issueRate is null
            ? "Kurz sa nepodarilo načítať. Platba je uložená bez kurzového rozdielu."
            : null;
        return (payRate, issueRate, diff, warning);
    }

    private async Task<decimal?> UnitsPerEurAsync(DateOnly date, string currency, CancellationToken ct)
    {
        var result = await fx.GetOnDateAsync(date, "EUR", [currency], ct);
        if (!result.Success || result.Data is null)
            return null;
        return result.Data.Rates.TryGetValue(currency, out var rate) && rate > 0 ? rate : null;
    }

    private static decimal Open(Invoice invoice)
    {
        var open = Money(invoice.Total - invoice.AmountPaid);
        return open < 0 ? 0 : open;
    }

    private static decimal Money(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string NormalizeSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return "manual";
        var trimmed = source.Trim().ToLowerInvariant();
        return trimmed.Length > 32 ? trimmed[..32] : trimmed;
    }

    private static string? Trim(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsFxPending(InvoicePayment payment)
    {
        var currency = (payment.Currency ?? "EUR").Trim().ToUpperInvariant();
        if (currency == "EUR")
            return false;
        if (payment.UnitsPerEur is null)
            return true;
        return payment.InvoiceId is not null && payment.IssueUnitsPerEur is null;
    }

    private static InvoicePaymentResponse ToResponse(InvoicePayment payment, string? invoiceNumber) => new(
        payment.Id,
        payment.InvoiceId,
        invoiceNumber,
        payment.Amount,
        payment.Currency,
        payment.PaidAt,
        payment.VariableSymbol,
        payment.Counterparty,
        payment.Note,
        payment.Source,
        payment.InvoiceId is null,
        payment.UnitsPerEur,
        payment.IssueUnitsPerEur,
        payment.FxDifferenceEur,
        payment.CreatedAt,
        IsFxPending(payment));

    private static ServiceResult<T> Fail<T>(ServiceResult error) =>
        ServiceResult<T>.Fail(error.Error!, error.StatusCode, error.ErrorCode);
}
