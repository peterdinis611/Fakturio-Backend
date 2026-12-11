namespace Fakturio.Api.Configuration;

/// <summary>
/// Feature flag for authenticated e-invoice send (MF Súkromná zóna / Peppol AS4).
/// Local ISDOC/UBL export and public lookups stay available regardless.
/// </summary>
public sealed class EInvoiceOptions
{
    public const string SectionName = "EInvoice";

    /// <summary>
    /// When false, MF/Peppol send and credential APIs return 501 and the UI shows „coming later“.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>User-facing copy hint for the product UI (optional override).</summary>
    public string ComingSoonMessage { get; set; } =
        "Odosielanie e-faktúr (MF / Peppol) pribudne neskôr.";
}
