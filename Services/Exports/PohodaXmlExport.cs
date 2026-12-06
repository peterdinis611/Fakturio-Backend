using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Services.Exports;

/// <summary>
/// Stormware Pohoda dataPack XML (invoice:invoice) for accountant import.
/// Compatible with common Pohoda XML import of issued invoices.
/// </summary>
public static class PohodaXmlExport
{
    private static readonly XNamespace Dat = "http://www.stormware.cz/schema/version_2/data.xsd";
    private static readonly XNamespace Inv = "http://www.stormware.cz/schema/version_2/invoice.xsd";
    private static readonly XNamespace Typ = "http://www.stormware.cz/schema/version_2/type.xsd";
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    public static byte[] Build(IReadOnlyList<Invoice> invoices, string? ico)
    {
        var packId = DateTime.UtcNow.ToString("yyyyMMddHHmmss", Ci);

        var root = new XElement(
            Dat + "dataPack",
            new XAttribute(XNamespace.Xmlns + "dat", Dat.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "inv", Inv.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "typ", Typ.NamespaceName),
            new XAttribute("id", $"fa-{packId}"),
            new XAttribute("ico", ico ?? ""),
            new XAttribute("application", "Fakturio"),
            new XAttribute("version", "2.0"),
            new XAttribute("note", "Export faktúr Fakturio"));

        var id = 1;
        foreach (var invoice in invoices.OrderBy(i => i.IssueDate).ThenBy(i => i.Number))
        {
            root.Add(BuildItem(invoice, id++));
        }

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root);
        using var ms = new MemoryStream();
        using (var writer = new StreamWriter(ms, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true))
        {
            doc.Save(writer);
        }

        return ms.ToArray();
    }

    private static XElement BuildItem(Invoice invoice, int id)
    {
        var invoiceType = invoice.DocumentType switch
        {
            InvoiceDocumentType.CreditNote => "issuedCreditNotice",
            InvoiceDocumentType.Proforma => "issuedAdvanceInvoice",
            InvoiceDocumentType.AdvanceTaxDocument => "issuedInvoice",
            _ => "issuedInvoice",
        };

        var header = new XElement(
            Inv + "invoiceHeader",
            new XElement(Inv + "invoiceType", invoiceType),
            new XElement(Inv + "number", new XElement(Typ + "numberRequested", invoice.Number)),
            new XElement(Inv + "symVar", invoice.VariableSymbol ?? ""),
            new XElement(Inv + "date", FormatDate(invoice.IssueDate)),
            new XElement(Inv + "dateTax", FormatDate(invoice.DeliveryDate ?? invoice.IssueDate)),
            new XElement(Inv + "dateDue", FormatDate(invoice.DueDate)),
            new XElement(
                Inv + "partnerIdentity",
                new XElement(
                    Typ + "address",
                    new XElement(Typ + "company", invoice.CustomerName),
                    new XElement(Typ + "city", invoice.CustomerCity ?? ""),
                    new XElement(Typ + "street", invoice.CustomerStreet ?? ""),
                    new XElement(Typ + "zip", invoice.CustomerPostalCode ?? ""),
                    new XElement(Typ + "ico", invoice.CustomerIco ?? ""),
                    new XElement(Typ + "dic", invoice.CustomerDic ?? ""),
                    !string.IsNullOrWhiteSpace(invoice.CustomerIcDph)
                        ? new XElement(Typ + "icDph", invoice.CustomerIcDph)
                        : null,
                    new XElement(
                        Typ + "country",
                        new XElement(Typ + "ids", (invoice.CustomerCountry ?? "SK").Trim().ToUpperInvariant())))),
            new XElement(Inv + "text", invoice.Notes ?? ""),
            new XElement(Inv + "paymentType", new XElement(Typ + "ids", PaymentIds(invoice.PaymentMethod))),
            InvoiceLegalTexts.IsReverseCharge(invoice)
                ? new XElement(Inv + "classificationVAT", new XElement(Typ + "ids", "VN"))
                : null);

        var detail = new XElement(Inv + "invoiceDetail");
        foreach (var item in invoice.Items.OrderBy(i => i.SortOrder))
        {
            detail.Add(new XElement(
                Inv + "invoiceItem",
                new XElement(Inv + "text", item.Description),
                new XElement(Inv + "quantity", Db(item.Quantity)),
                new XElement(Inv + "unit", item.Unit ?? ""),
                new XElement(Inv + "payVAT", "false"),
                new XElement(Inv + "rateVAT", RateLabel(item.VatRate)),
                new XElement(
                    Inv + "homeCurrency",
                    new XElement(Typ + "unitPrice", Db(item.UnitPrice)))));
        }

        var summary = new XElement(
            Inv + "invoiceSummary",
            new XElement(
                Inv + "homeCurrency",
                new XElement(Typ + "priceNone", "0"),
                new XElement(Typ + "priceLow", "0"),
                new XElement(Typ + "priceLowVAT", "0"),
                new XElement(Typ + "priceHigh", Db(invoice.Subtotal)),
                new XElement(Typ + "priceHighVAT", Db(invoice.VatTotal)),
                new XElement(Typ + "priceHighSum", Db(invoice.Total))));

        return new XElement(
            Dat + "dataPackItem",
            new XAttribute("id", $"fa-{id}"),
            new XAttribute("version", "2.0"),
            new XElement(
                Inv + "invoice",
                new XAttribute("version", "2.0"),
                header,
                detail,
                summary));
    }

    private static string FormatDate(DateOnly d) => d.ToString("yyyy-MM-dd", Ci);

    private static string Db(decimal value) => value.ToString("0.00", Ci);

    private static string RateLabel(decimal rate) => rate switch
    {
        <= 0 => "none",
        <= 5 => "third",
        <= 12 => "low",
        _ => "high",
    };

    private static string PaymentIds(string? method) =>
        string.Equals(method, "cash", StringComparison.OrdinalIgnoreCase) ? "hotově" : "příkazem";
}
