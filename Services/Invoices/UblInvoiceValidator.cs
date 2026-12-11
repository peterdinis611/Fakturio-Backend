using Fakturio.Api.Models;

namespace Fakturio.Api.Services.Invoices;

public sealed record UblValidationIssue(string Code, string Message, string Severity = "error");

public sealed record UblValidationResult(
    bool IsValid,
    IReadOnlyList<UblValidationIssue> Issues
);

/// <summary>Structural EN16931 / Peppol-oriented checks before send (not full Schematron).</summary>
public static class UblInvoiceValidator
{
    public static UblValidationResult Validate(Invoice invoice)
    {
        var issues = new List<UblValidationIssue>();

        if (string.IsNullOrWhiteSpace(invoice.Number))
            issues.Add(Err("number", "Číslo dokladu je povinné."));

        if (string.IsNullOrWhiteSpace(invoice.SellerName))
            issues.Add(Err("seller.name", "Dodávateľ: názov chýba."));
        if (string.IsNullOrWhiteSpace(invoice.SellerIco))
            issues.Add(Err("seller.ico", "Dodávateľ: IČO je povinné pre e-faktúru."));
        if (string.IsNullOrWhiteSpace(invoice.SellerStreet)
            || string.IsNullOrWhiteSpace(invoice.SellerCity)
            || string.IsNullOrWhiteSpace(invoice.SellerPostalCode))
            issues.Add(Err("seller.address", "Dodávateľ: adresa (ulica, mesto, PSČ) je povinná."));

        if (invoice.SellerIsVatPayer && string.IsNullOrWhiteSpace(invoice.SellerIcDph))
            issues.Add(Err("seller.ic_dph", "Dodávateľ platca DPH: IČ DPH je povinné."));

        if (string.IsNullOrWhiteSpace(invoice.CustomerName))
            issues.Add(Err("customer.name", "Odberateľ: názov chýba."));
        if (string.IsNullOrWhiteSpace(invoice.CustomerIco))
            issues.Add(Warn("customer.ico", "Odberateľ bez IČO — B2G/Peppol často vyžaduje identifikátor."));
        if (string.IsNullOrWhiteSpace(invoice.CustomerStreet)
            || string.IsNullOrWhiteSpace(invoice.CustomerCity)
            || string.IsNullOrWhiteSpace(invoice.CustomerPostalCode))
            issues.Add(Err("customer.address", "Odberateľ: adresa (ulica, mesto, PSČ) je povinná."));

        if (invoice.Items.Count == 0)
            issues.Add(Err("lines", "Faktúra musí mať aspoň jednu položku."));

        foreach (var item in invoice.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Description))
                issues.Add(Err("line.description", "Položka bez popisu."));
            if (item.Quantity == 0)
                issues.Add(Err("line.qty", $"Položka „{Truncate(item.Description)}“: množstvo nesmie byť 0."));
        }

        if (string.IsNullOrWhiteSpace(invoice.Currency) || invoice.Currency.Trim().Length != 3)
            issues.Add(Err("currency", "Mena musí byť ISO 4217 (3 znaky)."));

        if (invoice.DocumentType is InvoiceDocumentType.Proforma or InvoiceDocumentType.AdvanceTaxDocument)
            issues.Add(Err("document_type", "Proforma / daňový doklad k prijatej platbe nie sú podporené pre Peppol/MF UBL odoslanie."));

        if (invoice.Status == InvoiceStatus.Draft)
            issues.Add(Err("status", "Draft sa nedá odoslať ako e-faktúra — najprv vydaj doklad."));

        if (invoice.Status == InvoiceStatus.Cancelled)
            issues.Add(Err("status", "Zrušený doklad sa nedá odoslať."));

        var errors = issues.Where(i => i.Severity == "error").ToList();
        return new UblValidationResult(errors.Count == 0, issues);
    }

    /// <summary>B2G heuristic hints (does not block send).</summary>
    public static IReadOnlyList<UblValidationIssue> B2GHints(Customer? customer, string? participantId)
    {
        var hints = new List<UblValidationIssue>();
        if (customer is null)
            return hints;

        var looksPublic = customer.IsPublicSector || LooksPublicSectorName(customer.Name);
        if (!looksPublic)
            return hints;

        hints.Add(Warn(
            "b2g",
            "Odberateľ vyzerá ako verejný sektor (B2G) — e-faktúra (Peppol/MF) je často povinná."));

        if (string.IsNullOrWhiteSpace(participantId) && string.IsNullOrWhiteSpace(customer.PeppolParticipantId))
        {
            hints.Add(Warn(
                "b2g.peppol",
                "Chýba Peppol Participant ID odberateľa — over v Peppol directory alebo Súkromnej zóne."));
        }

        return hints;
    }

    public static bool LooksPublicSectorName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var n = name.Trim().ToLowerInvariant();
        string[] markers =
        [
            "ministerstvo", "úrad", "urad", "obec ", "mesto ", "mestský", "mestsky",
            "samospráv", "samosprav", "štátn", "statn", "verejn", "škol", "skol",
            "nemocnic", "univerzit", "slovenská republika", "slovenska republika",
            "finančná správa", "financna sprava", "sociálna poisťovňa", "socialna poistovna",
        ];
        return markers.Any(m => n.Contains(m, StringComparison.Ordinal));
    }

    private static UblValidationIssue Err(string code, string message) => new(code, message, "error");
    private static UblValidationIssue Warn(string code, string message) => new(code, message, "warning");

    private static string Truncate(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "?" : (value.Length <= 40 ? value : value[..40] + "…");
}
