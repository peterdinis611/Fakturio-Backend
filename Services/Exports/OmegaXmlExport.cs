using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Services.Exports;

/// <summary>
/// KROS Omega–oriented issued-invoice XML (Faktury/Faktura) for common accountant import.
/// </summary>
public static class OmegaXmlExport
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static byte[] Build(IReadOnlyList<Invoice> invoices, string? sellerIco)
    {
        var list = new XElement("Faktury");
        foreach (var invoice in invoices.OrderBy(i => i.IssueDate).ThenBy(i => i.Number))
        {
            list.Add(BuildInvoice(invoice));
        }

        var root = new XElement(
            "OmegaExport",
            new XAttribute("version", "1.0"),
            new XAttribute("aplikacia", "Fakturio"),
            new XAttribute("ico", sellerIco ?? ""),
            list);

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root);
        using var ms = new MemoryStream();
        using (var writer = new StreamWriter(ms, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true))
        {
            doc.Save(writer);
        }

        return ms.ToArray();
    }

    private static XElement BuildInvoice(Invoice invoice)
    {
        var typ = invoice.DocumentType switch
        {
            InvoiceDocumentType.Proforma => "ZF",
            InvoiceDocumentType.CreditNote => "DOB",
            InvoiceDocumentType.AdvanceTaxDocument => "DD",
            _ => "FA",
        };

        var polozky = new XElement("Polozky");
        foreach (var item in invoice.Items.OrderBy(i => i.SortOrder))
        {
            polozky.Add(new XElement(
                "Polozka",
                El("Nazov", item.Description),
                El("Mnozstvo", Db(item.Quantity)),
                El("MJ", item.Unit ?? ""),
                El("Cena", Db(item.UnitPrice)),
                El("SadzbaDPH", Db(item.VatRate)),
                El("Zaklad", Db(item.Subtotal)),
                El("DPH", Db(item.VatAmount)),
                El("Spolu", Db(item.Total))));
        }

        return new XElement(
            "Faktura",
            El("Cislo", invoice.Number),
            El("Typ", typ),
            El("DatumVystavenia", FormatDate(invoice.IssueDate)),
            El("DatumDodania", FormatDate(invoice.DeliveryDate ?? invoice.IssueDate)),
            El("DatumSplatnosti", FormatDate(invoice.DueDate)),
            El("VS", invoice.VariableSymbol ?? ""),
            El("KS", invoice.ConstantSymbol ?? ""),
            El("SS", invoice.SpecificSymbol ?? ""),
            El("Mena", invoice.Currency),
            El("RezimDPH", InvoiceLegalTexts.VatRegimeLabel(invoice)),
            El("PrenesenieDane", InvoiceLegalTexts.IsReverseCharge(invoice) ? "1" : "0"),
            new XElement(
                "Odberatel",
                El("Nazov", invoice.CustomerName),
                El("ICO", invoice.CustomerIco ?? ""),
                El("DIC", invoice.CustomerDic ?? ""),
                El("ICDPH", invoice.CustomerIcDph ?? ""),
                El("Ulice", invoice.CustomerStreet ?? ""),
                El("Mesto", invoice.CustomerCity ?? ""),
                El("PSC", invoice.CustomerPostalCode ?? ""),
                El("Stat", invoice.CustomerCountry ?? "SK")),
            El("Zaklad", Db(invoice.Subtotal)),
            El("DPH", Db(invoice.VatTotal)),
            El("Spolu", Db(invoice.Total)),
            El("Poznamka", invoice.Notes ?? ""),
            El("IBAN", invoice.BankIban ?? ""),
            polozky);
    }

    private static XElement El(string name, string value) => new(name, value ?? "");

    private static string Db(decimal value) => value.ToString("0.00", Inv);

    private static string FormatDate(DateOnly d) => d.ToString("yyyy-MM-dd", Inv);
}
