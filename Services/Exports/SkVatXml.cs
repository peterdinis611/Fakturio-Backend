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
        var sales = issued
            .Where(i => i.DocumentType is InvoiceDocumentType.Invoice or InvoiceDocumentType.AdvanceTaxDocument)
            .Where(i => !InvoiceLegalTexts.IsReverseCharge(i))
            .ToList();

        var a1 = sales.Where(i => HasSkVatId(i.CustomerIcDph, i.CustomerCountry)).ToList();
        var a2 = sales.Where(i => !HasSkVatId(i.CustomerIcDph, i.CustomerCountry)).ToList();
        var b1 = received.Where(i => !string.IsNullOrWhiteSpace(i.SellerIcDph)).ToList();
        var b2 = received.Where(i => string.IsNullOrWhiteSpace(i.SellerIcDph)).ToList();

        return Write(writer =>
        {
            writer.WriteStartElement("KontrolnyVykaz", "urn:fakturio:sk:kv-dph:1");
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

            writer.WriteStartElement("OSS");
            WriteOss(writer, issued);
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
        var lines = documents
            .Where(i => i.Flow == DocumentFlow.Issued)
            .Where(i => i.DocumentType is InvoiceDocumentType.Invoice
                or InvoiceDocumentType.CreditNote
                or InvoiceDocumentType.AdvanceTaxDocument)
            .Where(i => i.Status is InvoiceStatus.Issued or InvoiceStatus.Paid or InvoiceStatus.Overdue)
            .Where(InvoiceLegalTexts.IsReverseCharge)
            .Where(i => !string.IsNullOrWhiteSpace(i.CustomerIcDph))
            .SelectMany(i => ReferenceBases(i, referenceVatRate))
            .GroupBy(line => (Ic: line.IcDph, line.Rate, line.FromDocument))
            .OrderBy(g => g.Key.Ic)
            .ThenBy(g => g.Key.Rate)
            .ToList();

        return Write(writer =>
        {
            writer.WriteStartElement("SuhrnnyVykaz", "urn:fakturio:sk:sv-dph:1");
            WriteHeader(writer, company, year, month, "R");
            writer.WriteElementString("KodDodania", "2");

            writer.WriteStartElement("Odberatelia");
            foreach (var group in lines)
            {
                var sample = group.First();
                writer.WriteStartElement("Odberatel");
                writer.WriteElementString("IcDph", group.Key.Ic);
                writer.WriteElementString("Krajina", sample.Country);
                writer.WriteElementString("Kod", "2");
                writer.WriteElementString("Suma", Money(group.Sum(line => line.Base)));
                writer.WriteElementString("ReferencnaSadzba", Money(group.Key.Rate));
                writer.WriteElementString(
                    "ReferencnaSadzbaZdroj",
                    group.Key.FromDocument ? "sadzba_dokladu" : "predvolena_sadzba_firmy");
                writer.WriteElementString(
                    "PocetDokladov",
                    group.Select(line => line.InvoiceId).Distinct().Count().ToString(CultureInfo.InvariantCulture));
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
        });
    }

    /// <summary>
    /// B2C supplies to another EU member state. Still an accountant worksheet, not a signed eDane filing.
    /// </summary>
    private static void WriteOss(XmlWriter writer, IReadOnlyList<Invoice> issued)
    {
        var groups = issued
            .Where(IsOssSupply)
            .SelectMany(invoice =>
            {
                var sign = invoice.DocumentType == InvoiceDocumentType.CreditNote ? -1m : 1m;
                var country = (invoice.CustomerCountry ?? "").Trim().ToUpperInvariant();
                return invoice.Items
                    .GroupBy(item => item.VatRate)
                    .Select(group => new
                    {
                        Country = country,
                        Rate = group.Key,
                        Base = sign * group.Sum(item => item.Subtotal),
                        Vat = sign * group.Sum(item => item.VatAmount),
                        Id = invoice.Id,
                    });
            })
            .GroupBy(line => (line.Country, line.Rate))
            .OrderBy(g => g.Key.Country)
            .ThenBy(g => g.Key.Rate);

        foreach (var group in groups)
        {
            writer.WriteStartElement("Krajina");
            writer.WriteElementString("Kod", group.Key.Country);
            writer.WriteElementString("Sadzba", Money(group.Key.Rate));
            writer.WriteElementString("Zaklad", Money(group.Sum(line => line.Base)));
            writer.WriteElementString("Dan", Money(group.Sum(line => line.Vat)));
            writer.WriteElementString(
                "PocetDokladov",
                group.Select(line => line.Id).Distinct().Count().ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
        }
    }

    private static bool IsOssSupply(Invoice invoice)
    {
        if (invoice.DocumentType is not (InvoiceDocumentType.Invoice
            or InvoiceDocumentType.CreditNote
            or InvoiceDocumentType.AdvanceTaxDocument))
            return false;
        if (InvoiceLegalTexts.IsReverseCharge(invoice))
            return false;
        if (!string.IsNullOrWhiteSpace(invoice.CustomerIcDph))
            return false;

        var country = (invoice.CustomerCountry ?? "SK").Trim().ToUpperInvariant();
        return country != "SK" && InvoiceLegalTexts.IsEuMember(country);
    }

    private readonly record struct ReferenceBase(
        Guid InvoiceId,
        string IcDph,
        string Country,
        decimal Rate,
        bool FromDocument,
        decimal Base);

    private static IEnumerable<ReferenceBase> ReferenceBases(Invoice invoice, decimal fallbackRate)
    {
        var sign = invoice.DocumentType == InvoiceDocumentType.CreditNote ? -1m : 1m;
        var ic = invoice.CustomerIcDph!.Trim().ToUpperInvariant();
        var country = (invoice.CustomerCountry ?? "").Trim().ToUpperInvariant();
        var rated = invoice.Items.Where(item => item.VatRate > 0).GroupBy(item => item.VatRate).ToList();
        if (rated.Count == 0)
        {
            yield return new ReferenceBase(invoice.Id, ic, country, fallbackRate, false, sign * invoice.Subtotal);
            yield break;
        }

        foreach (var group in rated)
        {
            yield return new ReferenceBase(
                invoice.Id,
                ic,
                country,
                group.Key,
                true,
                sign * group.Sum(item => item.Subtotal));
        }
    }

    private static List<Invoice> TaxInvoices(IReadOnlyList<Invoice> documents, DocumentFlow flow) =>
        documents
            .Where(i => i.Flow == flow)
            .Where(i => i.Status is InvoiceStatus.Issued or InvoiceStatus.Paid or InvoiceStatus.Overdue)
            .Where(i => i.DocumentType is InvoiceDocumentType.Invoice
                or InvoiceDocumentType.CreditNote
                or InvoiceDocumentType.AdvanceTaxDocument)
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
