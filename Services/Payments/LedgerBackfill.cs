using Fakturio.Api.Data;
using Fakturio.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Payments;

/// <summary>
/// Paid invoices that predate the ledger have <see cref="Invoice.AmountPaid"/> set
/// and no payment row. Insert one row so the book is not empty.
/// Foreign-currency rows stay without a rate; the FX gap list can fill them later.
/// </summary>
public static class LedgerBackfill
{
    public static async Task ApplyAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (!await HasPaymentsTableAsync(db, ct))
            return;

        var missing = await db.Invoices
            .Where(i => i.AmountPaid > 0)
            .Where(i => !db.InvoicePayments.Any(p => p.InvoiceId == i.Id))
            .ToListAsync(ct);

        if (missing.Count == 0)
            return;

        foreach (var invoice in missing)
        {
            var currency = string.IsNullOrWhiteSpace(invoice.Currency)
                ? "EUR"
                : invoice.Currency.Trim().ToUpperInvariant();
            if (currency.Length > 3)
                currency = currency[..3];
            var eur = currency == "EUR";
            var counterparty = invoice.CustomerName.Trim();
            if (counterparty.Length > 200)
                counterparty = counterparty[..200];

            db.InvoicePayments.Add(new InvoicePayment
            {
                CompanyId = invoice.CompanyId,
                InvoiceId = invoice.Id,
                Amount = invoice.AmountPaid,
                Currency = currency,
                PaidAt = invoice.PaidAt ?? invoice.IssueDate,
                VariableSymbol = TrimSymbol(invoice.VariableSymbol),
                Counterparty = string.IsNullOrWhiteSpace(counterparty) ? null : counterparty,
                Note = "Historická úhrada doplnená do knihy platieb.",
                Source = "backfill",
                UnitsPerEur = eur ? 1m : null,
                IssueUnitsPerEur = eur ? invoice.IssueFxRate ?? 1m : invoice.IssueFxRate,
                FxDifferenceEur = eur ? 0m : null,
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private static string? TrimSymbol(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        return trimmed.Length > 20 ? trimmed[..20] : trimmed;
    }

    private static async Task<bool> HasPaymentsTableAsync(AppDbContext db, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(ct);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = connection.GetType().Name.Contains("Npgsql", StringComparison.Ordinal)
            ? """SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'InvoicePayments';"""
            : """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'InvoicePayments';""";
        var count = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return count > 0;
    }
}
