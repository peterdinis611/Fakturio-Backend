namespace Fakturio.Api.Models;

public class Invoice : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Number { get; set; } = string.Empty;
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public InvoiceDocumentType DocumentType { get; set; } = InvoiceDocumentType.Invoice;

    /// <summary>Issued (Faktúry) vs Received (Náklady).</summary>
    public DocumentFlow Flow { get; set; } = DocumentFlow.Issued;

    /// <summary>
    /// Original invoice for a credit note, or source proforma for a finalized tax invoice.
    /// </summary>
    public Guid? RelatedInvoiceId { get; set; }
    public Invoice? RelatedInvoice { get; set; }
    public string? RelatedInvoiceNumber { get; set; }

    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    // Snapshot of customer at issue time (immutable history)
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerIco { get; set; }
    public string? CustomerDic { get; set; }
    public string? CustomerIcDph { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerStreet { get; set; }
    public string? CustomerCity { get; set; }
    public string? CustomerPostalCode { get; set; }
    public string CustomerCountry { get; set; } = "SK";

    // Snapshot of seller at issue time
    public string? SellerName { get; set; }
    public string? SellerIco { get; set; }
    public string? SellerDic { get; set; }
    public string? SellerIcDph { get; set; }
    public bool SellerIsVatPayer { get; set; } = true;
    public string? SellerStreet { get; set; }
    public string? SellerCity { get; set; }
    public string? SellerPostalCode { get; set; }
    public string? SellerCountry { get; set; }

    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public DateOnly? DeliveryDate { get; set; }
    public DateOnly? PaidAt { get; set; }

    public string? CancelReason { get; set; }
    public DateOnly? CancelledAt { get; set; }

    public DateTime? LastReminderSentAt { get; set; }
    public int ReminderCount { get; set; }

    public string Currency { get; set; } = "EUR";
    public string? VariableSymbol { get; set; }
    public string? ConstantSymbol { get; set; }
    public string? SpecificSymbol { get; set; }
    public string? PaymentMethod { get; set; } = "bank_transfer";
    public string? BankIban { get; set; }
    public string? BankBic { get; set; }
    public string? Notes { get; set; }

    public decimal Subtotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal Total { get; set; }

    /// <summary>Sum of payments applied to this document, in <see cref="Currency"/>.</summary>
    public decimal AmountPaid { get; set; }

    /// <summary>Foreign-currency units per 1 EUR on the issue date. 1 for EUR.</summary>
    public decimal? IssueFxRate { get; set; }

    /// <summary>Realized FX gain (positive) or loss (negative) in EUR from payments.</summary>
    public decimal FxDifferenceEur { get; set; }

    /// <summary>When true, <see cref="PublicAccessToken"/> unlocks the public invoice page.</summary>
    public bool PublicLinkEnabled { get; set; }

    /// <summary>Opaque token for unauthenticated access (URL segment).</summary>
    public string? PublicAccessToken { get; set; }

    /// <summary>UTC expiry for the public link. Null = no expiry while enabled.</summary>
    public DateTime? PublicLinkExpiresAt { get; set; }

    /// <summary>Anonymous view count (best-effort).</summary>
    public int PublicLinkViewCount { get; set; }

    public DateTime? PublicLinkLastViewedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<InvoiceItem> Items { get; set; } = [];
    public ICollection<InvoiceAttachment> Attachments { get; set; } = [];
    public ICollection<InvoiceEDelivery> EDeliveries { get; set; } = [];
}
