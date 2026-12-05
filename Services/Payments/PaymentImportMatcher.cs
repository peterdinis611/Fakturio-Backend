using System.Globalization;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Payments;

public sealed record PaymentImportSourceRow(
    int LineNumber,
    string? RawVs,
    decimal? Amount,
    string? BookingDate,
    string? Counterparty,
    string? Note,
    string? Currency = null);

internal static class PaymentImportMatcher
{
    private const decimal AmountTolerance = 0.05m;

    public static async Task<PaymentImportPreviewResponse> MatchAsync(
        AppDbContext db,
        Guid companyId,
        IReadOnlyList<PaymentImportSourceRow> sourceRows,
        CancellationToken ct)
    {
        // Only issued-flow sales docs — never match received expenses.
        var openInvoices = await db.Invoices.AsNoTracking().Where(i => i.CompanyId == companyId)
            .Where(i =>
                i.Flow == DocumentFlow.Issued &&
                (i.Status == InvoiceStatus.Issued ||
                 i.Status == InvoiceStatus.Overdue ||
                 i.Status == InvoiceStatus.Paid))
            .Select(i => new
            {
                i.Id,
                i.Number,
                i.VariableSymbol,
                i.Total,
                i.AmountPaid,
                i.Currency,
                i.Status
            })
            .ToListAsync(ct);

        var byVs = openInvoices
            .Where(i => !string.IsNullOrWhiteSpace(i.VariableSymbol))
            .GroupBy(i => DigitsOnly(i.VariableSymbol!))
            .Where(g => g.Key.Length > 0)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = new List<PaymentImportRowResult>();
        var matched = 0;
        var ambiguous = 0;
        var unmatched = 0;
        var alreadyPaid = 0;
        var skipped = 0;
        var currencyMismatch = 0;
        var partial = 0;

        foreach (var source in sourceRows)
        {
            var rawVs = source.RawVs;
            var normalized = DigitsOnly(rawVs ?? "");

            if (string.IsNullOrWhiteSpace(normalized))
            {
                skipped++;
                rows.Add(Row(source, "skipped", null, null, null, null, "Missing variable symbol."));
                continue;
            }

            if (!byVs.TryGetValue(normalized, out var candidates) || candidates.Count == 0)
            {
                unmatched++;
                rows.Add(Row(source, "unmatched", null, null, null, null, "No invoice with this VS."));
                continue;
            }

            if (candidates.Count > 1)
            {
                ambiguous++;
                rows.Add(Row(source, "ambiguous", null, null, null, null,
                    $"Multiple invoices share VS {normalized}."));
                continue;
            }

            var inv = candidates[0];
            if (inv.Status == InvoiceStatus.Paid)
            {
                alreadyPaid++;
                rows.Add(Row(source, "already_paid", inv.Id, inv.Number, inv.Total, inv.Currency,
                    "Invoice is already paid."));
                continue;
            }

            var paymentCurrency = NormalizeCurrency(source.Currency);
            if (paymentCurrency is not null &&
                !string.Equals(paymentCurrency, inv.Currency, StringComparison.OrdinalIgnoreCase))
            {
                currencyMismatch++;
                rows.Add(Row(source, "currency_mismatch", inv.Id, inv.Number, inv.Total, inv.Currency,
                    $"Currency differs (payment {paymentCurrency} vs invoice {inv.Currency})."));
                continue;
            }

            if (source.Amount.HasValue)
            {
                var open = inv.Total - inv.AmountPaid;
                if (open < 0)
                    open = 0;
                var delta = open - source.Amount.Value;
                if (source.Amount.Value > open + AmountTolerance && source.Amount.Value > AmountTolerance)
                {
                    partial++;
                    rows.Add(Row(source, "overpayment", inv.Id, inv.Number, inv.Total, inv.Currency,
                        $"Overpayment (CSV {source.Amount.Value:0.00}, open {open:0.00} {inv.Currency}). The excess stays as unallocated credit."));
                    continue;
                }

                if (delta > AmountTolerance && source.Amount.Value > AmountTolerance)
                {
                    partial++;
                    rows.Add(Row(source, "partial", inv.Id, inv.Number, inv.Total, inv.Currency,
                        $"Partial payment (CSV {source.Amount.Value:0.00} of open {open:0.00} {inv.Currency})."));
                    continue;
                }

                if (Math.Abs(source.Amount.Value - open) > AmountTolerance && open <= AmountTolerance)
                {
                    unmatched++;
                    rows.Add(Row(source, "amount_mismatch", inv.Id, inv.Number, inv.Total, inv.Currency,
                        $"Amount differs (CSV {source.Amount.Value:0.00} vs open {open:0.00})."));
                    continue;
                }
            }

            matched++;
            rows.Add(Row(source, "matched", inv.Id, inv.Number, inv.Total, inv.Currency, null));
        }

        return new PaymentImportPreviewResponse(
            sourceRows.Count,
            matched,
            ambiguous,
            unmatched,
            alreadyPaid,
            skipped,
            currencyMismatch,
            partial,
            rows);
    }

    private static PaymentImportRowResult Row(
        PaymentImportSourceRow source,
        string status,
        Guid? invoiceId,
        string? invoiceNumber,
        decimal? invoiceTotal,
        string? invoiceCurrency,
        string? message)
    {
        var normalized = DigitsOnly(source.RawVs ?? "");
        return new(
            source.LineNumber,
            source.RawVs,
            string.IsNullOrEmpty(normalized) ? null : normalized,
            source.Amount,
            source.BookingDate,
            source.Counterparty,
            source.Note,
            status,
            invoiceId,
            invoiceNumber,
            invoiceTotal,
            invoiceCurrency,
            message,
            NormalizeCurrency(source.Currency));
    }

    internal static string DigitsOnly(string value) =>
        new(value.Where(char.IsDigit).ToArray());

    internal static string? NormalizeCurrency(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var cleaned = raw.Trim().ToUpperInvariant();
        if (cleaned.Length == 3 && cleaned.All(char.IsLetter))
            return cleaned;
        return null;
    }

    internal static decimal? ParseAmount(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var cleaned = raw.Trim()
            .Replace("€", "", StringComparison.Ordinal)
            .Replace("EUR", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "")
            .Replace("\u00a0", "");

        if (cleaned.Contains(',') && cleaned.Contains('.'))
            cleaned = cleaned.Replace(".", "").Replace(',', '.');
        else if (cleaned.Contains(','))
            cleaned = cleaned.Replace(',', '.');

        return decimal.TryParse(
            cleaned,
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var amount)
            ? amount
            : null;
    }

    internal static string? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var trimmed = raw.Trim().TrimStart('+');

        var formats = new[]
        {
            "yyyy-MM-dd", "d.M.yyyy", "dd.MM.yyyy", "d/M/yyyy", "dd/MM/yyyy", "d.M.yy"
        };

        if (DateOnly.TryParseExact(
                trimmed,
                formats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (DateOnly.TryParse(trimmed, CultureInfo.GetCultureInfo("sk-SK"), DateTimeStyles.None, out date))
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return null;
    }
}
