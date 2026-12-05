using System.Globalization;
using System.Text;
using System.Xml;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Services.Exports;

/// <summary>
/// Kontrolný výkaz and súhrnný výkaz shaped for a Slovak VAT return.
/// Sections follow the FS DPH split (A1/A2/B1/B2/C1 and EC customer totals).
/// This is an accountant export, not a signed eDane podanie.
/// </summary>
public static class SkVatXml
{
    public static byte[] KontrolnyVykaz(CompanySettings company, IReadOnlyList<Invoice> documents, int year, int month)
    {
        var issued = TaxInvoices(documents, DocumentFlow.Issued);
        var received = TaxInvoices(documents, DocumentFlow.Received);
        var credits = issued.Where(i => i.DocumentType == InvoiceDocumentType.CreditNote).ToList();
        var sales = issued.Where(i => i.DocumentType == InvoiceDocumentType.Invoice && !InvoiceLegalTexts.IsReverseCharge(i)).ToList();

        var a1 = sales.Where(i => HasSkVatId(i.CustomerIcDph, i.CustomerCountry)).ToList();
        var a2 = sales.Where(i => !HasSkVatId(i.CustomerIcDph, i.CustomerCountry)).ToList();
        var b1 = received.Where(i => !string.IsNullOrWhiteSpace(i.SellerIcDph)).ToList();
        var b2 = received.Where(i => string.IsNullOrWhiteSpace(i.SellerIcDph)).ToList();

        return Write(writer =>
        {
            writer.WriteStartElement("KontrolnyVykaz");
            writer.WriteAttributeString("xmlns", "urn:fakturio:sk:kv-dph:1");
            WriteHeader(writer, company, year, month, "R");

            writer.WriteStartElement("A1");
            foreach (var invoice in a1)
                WriteInvoiceRows(writer, invoice, invoice.CustomerIcDph, sign: 1);
            writer.WriteEndElement();

            writer.WriteStartElement("A2");
            WriteRateSummary(writer, a2, sign: 1);
            writer.WriteEndElement();

            writer.WriteStartElement("B1");
            foreach (var invoice in b1)
                WriteInvoiceRows(writer, invoice, invoice.SellerIcDph, sign: 1);
            writer.WriteEndElement();

            writer.WriteStartElement("B2");
            WriteRateSummary(writer, b2, sign: 1);
            writer.WriteEndElement();

            writer.WriteStartElement("C1");
            foreach (var invoice in credits)
                WriteInvoiceRows(writer, invoice, invoice.CustomerIcDph, sign: -1);
            writer.WriteEndElement();

            writer.WriteEndElement();
        });
    }

    public static byte[] SuhrnnyVykaz(
        CompanySettings company,
        IReadOnlyList<Invoice> documents,
        int year,
        int month,
        decimal referenceVatRate)
    {
        var groups = documents
            .Where(i => i.Flow == DocumentFlow.Issued)
            .Where(i => i.DocumentType is InvoiceDocumentType.Invoice or InvoiceDocumentType.CreditNote)
            .Where(i => i.Status is InvoiceStatus.Issued or InvoiceStatus.Paid or InvoiceStatus.Overdue)
            .Where(InvoiceLegalTexts.IsReverseCharge)
            .Where(i => !string.IsNullOrWhiteSpace(i.CustomerIcDph))
            .GroupBy(i => i.CustomerIcDph!.Trim().ToUpperInvariant())
            .OrderBy(g => g.Key)
            .ToList();

        return Write(writer =>
        {
            writer.WriteStartElement("SuhrnnyVykaz");
            writer.WriteAttributeString("xmlns", "urn:fakturio:sk:sv-dph:1");
            WriteHeader(writer, company, year, month, "R");
            writer.WriteElementString("KodDodania", "2");
            writer.WriteElementString("ReferencnaSadzba", Money(referenceVatRate));

            writer.WriteStartElement("Odberatelia");
            foreach (var group in groups)
            {
                var sample = group.First();
                var signBase = group.Sum(i =>
                {
                    var sign = i.DocumentType == InvoiceDocumentType.CreditNote ? -1m : 1m;
                    return i.Subtotal * sign;
                });
                writer.WriteStartElement("Odberatel");
                writer.WriteElementString("IcDph", group.Key);
                writer.WriteElementString("Krajina", (sample.CustomerCountry ?? "").Trim().ToUpperInvariant());
                writer.WriteElementString("Kod", "2");
                writer.WriteElementString("Suma", Money(signBase));
                writer.WriteElementString("ReferencnaSadzba", Money(referenceVatRate));
                writer.WriteElementString("PocetDokladov", group.Count().ToString(CultureInfo.InvariantCulture));
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
        });
    }

    private static List<Invoice> TaxInvoices(IReadOnlyList<Invoice> documents, DocumentFlow flow) =>
        documents
            .Where(i => i.Flow == flow)
            .Where(i => i.Status is InvoiceStatus.Issued or InvoiceStatus.Paid or InvoiceStatus.Overdue)
            .Where(i => i.DocumentType is InvoiceDocumentType.Invoice or InvoiceDocumentType.CreditNote)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToList();

    private static bool HasSkVatId(string? icDph, string? country)
    {
        if (string.IsNullOrWhiteSpace(icDph))
            return false;
        var buyer = (country ?? "SK").Trim().ToUpperInvariant();
        return buyer is "SK" or "";
    }

    private static void WriteHeader(XmlWriter writer, CompanySettings company, int year, int month, string kind)
    {
        writer.WriteStartElement("Hlavicka");
        writer.WriteElementString("IcDph", company.IcDph ?? "");
        writer.WriteElementString("Dic", company.Dic ?? "");
        writer.WriteElementString("Ico", company.Ico ?? "");
        writer.WriteElementString("Nazov", company.Name);
        writer.WriteElementString("Rok", year.ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("Mesiac", month.ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("Druh", kind);
        writer.WriteEndElement();
    }

    private static void WriteInvoiceRows(XmlWriter writer, Invoice invoice, string? partnerVatId, int sign)
    {
        var lines = invoice.Items
            .GroupBy(i => i.VatRate)
            .OrderBy(g => g.Key);
        foreach (var group in lines)
        {
            writer.WriteStartElement("Riadok");
            writer.WriteElementString("PartnerIcDph", partnerVatId ?? "");
            writer.WriteElementString("Krajina", PartnerCountry(invoice));
            writer.WriteElementString("CisloDokladu", invoice.Number);
            writer.WriteElementString("PovodnyDoklad", invoice.RelatedInvoiceNumber ?? "");
            writer.WriteElementString("Datum", (invoice.DeliveryDate ?? invoice.IssueDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            var regime = InvoiceLegalTexts.IsReverseCharge(invoice) ? "reverse_charge" : "domestic";
            writer.WriteElementString("Rezim", regime);
            writer.WriteElementString("Sadzba", Money(group.Key));
            writer.WriteElementString("Zaklad", Money(sign * group.Sum(i => i.Subtotal)));
            writer.WriteElementString("Dan", Money(sign * group.Sum(i => i.VatAmount)));
            writer.WriteEndElement();
        }
    }

    private static void WriteRateSummary(XmlWriter writer, IReadOnlyList<Invoice> invoices, int sign)
    {
        var lines = invoices
            .SelectMany(i => i.Items.Select(item => new { item.VatRate, item.Subtotal, item.VatAmount, InvoiceId = i.Id }))
            .GroupBy(l => l.VatRate)
            .OrderBy(g => g.Key);
        foreach (var group in lines)
        {
            writer.WriteStartElement("Riadok");
            writer.WriteElementString("Sadzba", Money(group.Key));
            writer.WriteElementString("PocetDokladov", group.Select(x => x.InvoiceId).Distinct().Count().ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString("Zaklad", Money(sign * group.Sum(x => x.Subtotal)));
            writer.WriteElementString("Dan", Money(sign * group.Sum(x => x.VatAmount)));
            writer.WriteEndElement();
        }
    }

    private static string PartnerCountry(Invoice invoice) =>
        invoice.Flow == DocumentFlow.Received
            ? (invoice.SellerCountry ?? "SK").Trim().ToUpperInvariant()
            : (invoice.CustomerCountry ?? "SK").Trim().ToUpperInvariant();

    private static string Money(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    private static byte[] Write(Action<XmlWriter> body)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            OmitXmlDeclaration = false,
        };
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            writer.WriteStartDocument();
            body(writer);
            writer.WriteEndDocument();
        }

        return stream.ToArray();
    }
}
