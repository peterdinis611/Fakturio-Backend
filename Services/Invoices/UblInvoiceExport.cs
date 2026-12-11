using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Fakturio.Api.Models;

namespace Fakturio.Api.Services.Invoices;

/// <summary>
/// UBL 2.1 invoice / credit note (EN 16931 / Peppol BIS Billing 3.0 oriented).
/// Suitable for MF SR eInvoice (ubl2.1) and Peppol access points.
/// </summary>
public static class UblInvoiceExport
{
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    private static readonly XNamespace InvoiceNs = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static readonly XNamespace CreditNoteNs = "urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const string CustomizationId =
        "urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0";

    public const string ProfileId = "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0";

    public static string Build(Invoice invoice)
    {
        var isCredit = invoice.DocumentType == InvoiceDocumentType.CreditNote;
        var rootNs = isCredit ? CreditNoteNs : InvoiceNs;
        var rootName = isCredit ? "CreditNote" : "Invoice";
        var typeCode = isCredit ? "381" : "380";
        var lineName = isCredit ? "CreditNoteLine" : "InvoiceLine";
        var qtyName = isCredit ? "CreditedQuantity" : "InvoicedQuantity";

        var issueDate = invoice.IssueDate.ToString("yyyy-MM-dd", Inv);
        var dueDate = invoice.DueDate.ToString("yyyy-MM-dd", Inv);
        var taxPoint = (invoice.DeliveryDate ?? invoice.IssueDate).ToString("yyyy-MM-dd", Inv);
        var currency = string.IsNullOrWhiteSpace(invoice.Currency) ? "EUR" : invoice.Currency.Trim().ToUpperInvariant();

        var children = new List<object>
        {
            new XAttribute(XNamespace.Xmlns + "cac", Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc),
            new XElement(Cbc + "CustomizationID", CustomizationId),
            new XElement(Cbc + "ProfileID", ProfileId),
            new XElement(Cbc + "ID", invoice.Number),
            new XElement(Cbc + "IssueDate", issueDate),
        };

        if (!isCredit)
            children.Add(new XElement(Cbc + "DueDate", dueDate));

        children.Add(isCredit
            ? new XElement(Cbc + "CreditNoteTypeCode", typeCode)
            : new XElement(Cbc + "InvoiceTypeCode", typeCode));

        if (!string.IsNullOrWhiteSpace(invoice.Notes))
            children.Add(new XElement(Cbc + "Note", invoice.Notes.Trim()));

        children.Add(new XElement(Cbc + "TaxPointDate", taxPoint));
        children.Add(new XElement(Cbc + "DocumentCurrencyCode", currency));
        if (!string.IsNullOrWhiteSpace(invoice.VariableSymbol))
            children.Add(new XElement(Cbc + "BuyerReference", invoice.VariableSymbol.Trim()));

        if (isCredit && !string.IsNullOrWhiteSpace(invoice.RelatedInvoiceNumber))
        {
            children.Add(new XElement(
                Cac + "BillingReference",
                new XElement(
                    Cac + "InvoiceDocumentReference",
                    new XElement(Cbc + "ID", invoice.RelatedInvoiceNumber))));
        }

        children.Add(BuildParty("AccountingSupplierParty",
            invoice.SellerName, invoice.SellerIco, invoice.SellerDic, invoice.SellerIcDph,
            invoice.SellerStreet, invoice.SellerCity, invoice.SellerPostalCode, invoice.SellerCountry,
            invoice.SellerIsVatPayer));

        children.Add(BuildParty("AccountingCustomerParty",
            invoice.CustomerName, invoice.CustomerIco, invoice.CustomerDic, invoice.CustomerIcDph,
            invoice.CustomerStreet, invoice.CustomerCity, invoice.CustomerPostalCode, invoice.CustomerCountry,
            !string.IsNullOrWhiteSpace(invoice.CustomerIcDph)));

        if (!string.IsNullOrWhiteSpace(invoice.BankIban))
        {
            children.Add(new XElement(
                Cac + "PaymentMeans",
                new XElement(Cbc + "PaymentMeansCode", "30"),
                string.IsNullOrWhiteSpace(invoice.VariableSymbol)
                    ? null
                    : new XElement(Cbc + "PaymentID", invoice.VariableSymbol.Trim()),
                new XElement(
                    Cac + "PayeeFinancialAccount",
                    new XElement(Cbc + "ID", invoice.BankIban.Trim()),
                    string.IsNullOrWhiteSpace(invoice.BankBic)
                        ? null
                        : new XElement(
                            Cac + "FinancialInstitutionBranch",
                            new XElement(Cbc + "ID", invoice.BankBic.Trim())))));
        }

        var vatGroups = invoice.Items
            .GroupBy(i => i.VatRate)
            .OrderBy(g => g.Key)
            .ToList();

        var taxSubTotals = vatGroups.Select(g =>
        {
            var category = VatCategory(g.Key, invoice.SellerIsVatPayer);
            return new XElement(
                Cac + "TaxSubtotal",
                new XElement(Cbc + "TaxableAmount", new XAttribute("currencyID", currency), Dec(g.Sum(i => i.Subtotal))),
                new XElement(Cbc + "TaxAmount", new XAttribute("currencyID", currency), Db(g.Sum(i => i.VatAmount))),
                new XElement(
                    Cac + "TaxCategory",
                    new XElement(Cbc + "ID", category),
                    new XElement(Cbc + "Percent", Db(g.Key)),
                    category is "Z" or "E"
                        ? new XElement(Cbc + "TaxExemptionReasonCode", invoice.SellerIsVatPayer ? "vatex-eu-ae" : "vatex-eu-o")
                        : null,
                    new XElement(
                        Cac + "TaxScheme",
                        new XElement(Cbc + "ID", "VAT"))));
        });

        children.Add(new XElement(
            Cac + "TaxTotal",
            new XElement(Cbc + "TaxAmount", new XAttribute("currencyID", currency), Db(invoice.VatTotal)),
            taxSubTotals));

        children.Add(new XElement(
            Cac + "LegalMonetaryTotal",
            new XElement(Cbc + "LineExtensionAmount", new XAttribute("currencyID", currency), Db(invoice.Subtotal)),
            new XElement(Cbc + "TaxExclusiveAmount", new XAttribute("currencyID", currency), Db(invoice.Subtotal)),
            new XElement(Cbc + "TaxInclusiveAmount", new XAttribute("currencyID", currency), Db(invoice.Total)),
            new XElement(Cbc + "PayableAmount", new XAttribute("currencyID", currency), Db(invoice.Total))));

        var lineNo = 1;
        foreach (var item in invoice.Items.OrderBy(i => i.SortOrder))
        {
            var category = VatCategory(item.VatRate, invoice.SellerIsVatPayer);
            children.Add(new XElement(
                Cac + lineName,
                new XElement(Cbc + "ID", lineNo.ToString(Inv)),
                new XElement(
                    Cbc + qtyName,
                    new XAttribute("unitCode", MapUnitCode(item.Unit)),
                    DbQty(item.Quantity)),
                new XElement(Cbc + "LineExtensionAmount", new XAttribute("currencyID", currency), Db(item.Subtotal)),
                new XElement(
                    Cac + "Item",
                    new XElement(Cbc + "Description", item.Description),
                    new XElement(Cbc + "Name", Truncate(item.Description, 100)),
                    new XElement(
                        Cac + "ClassifiedTaxCategory",
                        new XElement(Cbc + "ID", category),
                        new XElement(Cbc + "Percent", Db(item.VatRate)),
                        new XElement(
                            Cac + "TaxScheme",
                            new XElement(Cbc + "ID", "VAT")))),
                new XElement(
                    Cac + "Price",
                    new XElement(Cbc + "PriceAmount", new XAttribute("currencyID", currency), Db(item.UnitPrice)))));
            lineNo++;
        }

        var root = new XElement(rootNs + rootName, children);
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
        var sb = new StringBuilder();
        using (var writer = new StringWriter(sb))
            doc.Save(writer, SaveOptions.DisableFormatting);
        return sb.ToString();
    }

    private static XElement BuildParty(
        string elementName,
        string? name,
        string? ico,
        string? dic,
        string? icDph,
        string? street,
        string? city,
        string? postalCode,
        string? country,
        bool vatPayer)
    {
        var countryCode = string.IsNullOrWhiteSpace(country) ? "SK" : country.Trim().ToUpperInvariant();
        var party = new XElement(Cac + "Party");

        if (!string.IsNullOrWhiteSpace(ico))
        {
            party.Add(new XElement(
                Cac + "PartyIdentification",
                new XElement(Cbc + "ID", new XAttribute("schemeID", "0188"), ico.Trim())));
        }

        party.Add(new XElement(
            Cac + "PartyName",
            new XElement(Cbc + "Name", name ?? "")));

        party.Add(new XElement(
            Cac + "PostalAddress",
            new XElement(Cbc + "StreetName", street ?? ""),
            new XElement(Cbc + "CityName", city ?? ""),
            new XElement(Cbc + "PostalZone", postalCode ?? ""),
            new XElement(
                Cac + "Country",
                new XElement(Cbc + "IdentificationCode", countryCode))));

        var companyId = TaxCompanyId(icDph, dic, countryCode);
        if (!string.IsNullOrWhiteSpace(companyId) || vatPayer)
        {
            party.Add(new XElement(
                Cac + "PartyTaxScheme",
                new XElement(Cbc + "CompanyID", companyId),
                new XElement(
                    Cac + "TaxScheme",
                    new XElement(Cbc + "ID", "VAT"))));
        }

        party.Add(new XElement(
            Cac + "PartyLegalEntity",
            new XElement(Cbc + "RegistrationName", name ?? ""),
            string.IsNullOrWhiteSpace(ico)
                ? null
                : new XElement(Cbc + "CompanyID", new XAttribute("schemeID", "0188"), ico.Trim())));

        return new XElement(Cac + elementName, party);
    }

    private static string TaxCompanyId(string? icDph, string? dic, string countryCode)
    {
        if (!string.IsNullOrWhiteSpace(icDph))
            return icDph.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(dic))
            return "";

        return dic.StartsWith(countryCode, StringComparison.OrdinalIgnoreCase)
            ? dic.Trim().ToUpperInvariant()
            : $"{countryCode}{dic.Trim()}";
    }

    private static string VatCategory(decimal rate, bool sellerVatPayer)
    {
        if (!sellerVatPayer)
            return "E";
        return rate <= 0 ? "Z" : "S";
    }

    private static string MapUnitCode(string unit)
    {
        var key = unit.Trim().ToLowerInvariant();
        return key switch
        {
            "hod" or "h" or "hod." => "HUR",
            "kg" => "KGM",
            "m" => "MTR",
            "m2" or "m²" => "MTK",
            "l" or "litr" => "LTR",
            _ => "C62"
        };
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static string Db(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.00", Inv);

    private static string DbQty(decimal value) =>
        value.ToString("0.####", Inv);
}
