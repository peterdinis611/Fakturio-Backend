namespace Fakturio.Api.Models;

public class CompanySettings
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Owning user — 1:1 for solo SaaS tenancy.</summary>
    public Guid UserId { get; set; }
    public AppUser? User { get; set; }

    // Identity
    public string Name { get; set; } = string.Empty;
    public string? LegalForm { get; set; }
    public string? Ico { get; set; }
    public string? Dic { get; set; }
    public string? IcDph { get; set; }
    public bool IsVatPayer { get; set; } = true;
    public string? CommercialRegister { get; set; }

    // Contact
    public string? Email { get; set; }
    public string? InvoiceEmail { get; set; }
    public string? Phone { get; set; }
    public string? Website { get; set; }
    public string? ContactPerson { get; set; }

    // Address
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }
    public string Country { get; set; } = "SK";

    // Banking
    public string? BankIban { get; set; }
    public string? BankBic { get; set; }
    public string? BankName { get; set; }

    /// <summary>FIO Banka API token (DataProtection-encrypted at rest). Null = CSV-only import.</summary>
    public string? FioBankToken { get; set; }

    // E-invoice (MF SR Súkromná zóna + Peppol)
    /// <summary>MF eInvoice user id used as JWT <c>sub</c> claim.</summary>
    public int? MfEinvoiceUserId { get; set; }

    /// <summary>RSA private key PEM for MF API Key auth (DataProtection-encrypted).</summary>
    public string? MfEinvoicePrivateKeyPem { get; set; }

    /// <summary>Use MF dev API host when true.</summary>
    public bool MfEinvoiceUseDev { get; set; }

    /// <summary>Own Peppol participant id (e.g. 0245:DIČ or 9915:DIČ in sandbox).</summary>
    public string? PeppolParticipantId { get; set; }

    /// <summary>Optional SAPI / access-point client id (per company).</summary>
    public string? PeppolClientId { get; set; }

    /// <summary>Optional SAPI client secret (DataProtection-encrypted).</summary>
    public string? PeppolClientSecret { get; set; }

    // Invoice defaults
    public int DefaultDueDays { get; set; } = 14;
    public decimal DefaultVatRate { get; set; } = 23m;
    public string DefaultCurrency { get; set; } = "EUR";
    public string? InvoicePrefix { get; set; }
    /// <summary>Prefix for zálohové / proforma (default ZF).</summary>
    public string? ProformaPrefix { get; set; }
    /// <summary>Prefix for dobropisy (default DOB).</summary>
    public string? CreditNotePrefix { get; set; }
    public string? DefaultPaymentMethod { get; set; } = "bank_transfer";
    public string? DefaultConstantSymbol { get; set; }
    public string? DefaultInvoiceNotes { get; set; }
    public string? InvoiceFooter { get; set; }

    /// <summary>PDF layout: classic | modern | compact.</summary>
    public string InvoicePdfTemplate { get; set; } = InvoicePdfTemplates.Classic;

    // Branding / misc
    public string? LogoUrl { get; set; }
    public string? Notes { get; set; }

    /// <summary>Inclusive last day of the closed books. Null = nothing locked.</summary>
    public DateOnly? BooksLockedThrough { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
