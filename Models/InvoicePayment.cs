namespace Fakturio.Api.Models;

/// <summary>
/// One cash movement. <see cref="InvoiceId"/> null means the amount is still unallocated
/// (bank credit, or the excess of an overpayment).
/// </summary>
public class InvoicePayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EUR";
    public DateOnly PaidAt { get; set; }
    public string? VariableSymbol { get; set; }
    public string? Counterparty { get; set; }
    public string? Note { get; set; }

    /// <summary>manual, import, overpayment, allocation.</summary>
    public string Source { get; set; } = "manual";

    /// <summary>Idempotency key from a bank import row.</summary>
    public string? ExternalRef { get; set; }

    /// <summary>When this row is the unallocated remainder of another payment.</summary>
    public Guid? SourcePaymentId { get; set; }

    /// <summary>Foreign units per 1 EUR on <see cref="PaidAt"/>. 1 for EUR.</summary>
    public decimal? UnitsPerEur { get; set; }

    /// <summary>Foreign units per 1 EUR on the invoice issue date.</summary>
    public decimal? IssueUnitsPerEur { get; set; }

    /// <summary>EUR value at payment minus EUR value at issue, for the applied amount.</summary>
    public decimal? FxDifferenceEur { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
