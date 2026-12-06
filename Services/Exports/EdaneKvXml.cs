using System.Globalization;
using System.Text;
using System.Xml;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Services.Exports;

/// <summary>
/// Official FS eDane Kontrolný výkaz XML (KVDPHv25 / kv_dph_2025.xsd).
/// Importable into eDane / portál FS — not a signed podanie by itself.
/// </summary>
public static class EdaneKvXml
{
    public const string Namespace = "https://ekr.financnasprava.sk/Formulare/XSD/kv_dph_2025.xsd";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static byte[] KontrolnyVykaz(
        CompanySettings company,
        IReadOnlyList<Invoice> documents,
        int year,
        int month,
        string druh = "R")
    {
        if (year < 2025)
            throw new ArgumentOutOfRangeException(nameof(year), "KVDPHv25 applies from 2025.");

        var icDph = NormalizeSkIcDph(company.IcDph);
        if (string.IsNullOrEmpty(icDph))
            throw new InvalidOperationException("Company IČ DPH (SK##########) is required for eDane KV.");

        var issued = TaxDocs(documents, DocumentFlow.Issued);
        var received = TaxDocs(documents, DocumentFlow.Received);

        var a1 = issued
            .Where(i => i.DocumentType is InvoiceDocumentType.Invoice or InvoiceDocumentType.AdvanceTaxDocument)
            .Where(i => !InvoiceLegalTexts.IsReverseCharge(i))
            .Where(i => i.VatTotal != 0 || i.Items.Any(x => x.VatRate > 0))
            .ToList();

        var b1 = received.Where(InvoiceLegalTexts.IsReverseCharge).ToList();
        var b2 = received
            .Where(i => !InvoiceLegalTexts.IsReverseCharge(i))
            .Where(i => !string.IsNullOrWhiteSpace(NormalizeSkIcDph(i.SellerIcDph)))
            .ToList();
        var b31Source = received
            .Where(i => !InvoiceLegalTexts.IsReverseCharge(i))
            .Where(i => string.IsNullOrWhiteSpace(NormalizeSkIcDph(i.SellerIcDph)))
            .ToList();

        var c1 = issued.Where(i => i.DocumentType == InvoiceDocumentType.CreditNote).ToList();
        var c2 = received.Where(i => i.DocumentType == InvoiceDocumentType.CreditNote).ToList();

        return Write(writer =>
        {
            writer.WriteStartElement("KVDPH_2025", Namespace);

            writer.WriteStartElement("Identifikacia", Namespace);
            writer.WriteElementString("IcDphPlatitela", Namespace, icDph);
            writer.WriteElementString("Druh", Namespace, druh);
            writer.WriteStartElement("Obdobie", Namespace);
            writer.WriteElementString("Rok", Namespace, year.ToString(Inv));
            writer.WriteElementString("Mesiac", Namespace, month.ToString(Inv));
            writer.WriteEndElement();
            writer.WriteElementString("Nazov", Namespace, company.Name ?? "");
            writer.WriteElementString("Stat", Namespace, (company.Country ?? "SK").Trim().ToUpperInvariant());
            writer.WriteElementString("Obec", Namespace, company.City ?? "");
            if (!string.IsNullOrWhiteSpace(company.PostalCode))
                writer.WriteElementString("PSC", Namespace, company.PostalCode.Trim());
            if (!string.IsNullOrWhiteSpace(company.Street))
                writer.WriteElementString("Ulica", Namespace, company.Street.Trim());
            if (!string.IsNullOrWhiteSpace(company.Phone))
                writer.WriteElementString("Tel", Namespace, company.Phone.Trim());
            if (!string.IsNullOrWhiteSpace(company.Email ?? company.InvoiceEmail))
                writer.WriteElementString("Email", Namespace, (company.Email ?? company.InvoiceEmail)!.Trim());
            writer.WriteEndElement();

            writer.WriteStartElement("Transakcie", Namespace);

            foreach (var invoice in a1)
            foreach (var group in RateGroups(invoice))
            {
                writer.WriteStartElement("A1", Namespace);
                var odb = NormalizeIcDphAny(invoice.CustomerIcDph);
                if (!string.IsNullOrEmpty(odb))
                    writer.WriteAttributeString("Odb", odb);
                writer.WriteAttributeString("F", CleanNumber(invoice.Number));
                writer.WriteAttributeString("Den", Den(invoice));
                writer.WriteAttributeString("Z", Money(group.Base));
                writer.WriteAttributeString("D", Money(group.Vat));
                writer.WriteAttributeString("S", RateInt(group.Rate));
                writer.WriteEndElement();
            }

            // A2 (§69/12 special goods) — omitted until SCS codes exist on line items.

            foreach (var invoice in b1)
            foreach (var group in RateGroups(invoice))
            {
                writer.WriteStartElement("B1", Namespace);
                var dod = NormalizeIcDphAny(invoice.SellerIcDph);
                if (!string.IsNullOrEmpty(dod))
                    writer.WriteAttributeString("Dod", dod);
                writer.WriteAttributeString("F", CleanNumber(invoice.Number));
                writer.WriteAttributeString("Den", Den(invoice));
                writer.WriteAttributeString("Z", Money(group.Base));
                writer.WriteAttributeString("D", Money(group.Vat));
                writer.WriteAttributeString("S", RateInt(group.Rate));
                writer.WriteAttributeString("O", Money(group.Vat)); // full deduction assumed
                writer.WriteEndElement();
            }

            foreach (var invoice in b2)
            foreach (var group in RateGroups(invoice))
            {
                writer.WriteStartElement("B2", Namespace);
                writer.WriteAttributeString("Dod", NormalizeSkIcDph(invoice.SellerIcDph)!);
                writer.WriteAttributeString("F", CleanNumber(invoice.Number));
                writer.WriteAttributeString("Den", Den(invoice));
                writer.WriteAttributeString("Z", Money(group.Base));
                writer.WriteAttributeString("D", Money(group.Vat));
                writer.WriteAttributeString("S", RateInt(group.Rate));
                writer.WriteAttributeString("O", Money(group.Vat));
                writer.WriteEndElement();
            }

            if (b31Source.Count > 0)
            {
                writer.WriteStartElement("B31", Namespace);
                writer.WriteAttributeString("Z", Money(b31Source.Sum(i => i.Subtotal)));
                writer.WriteAttributeString("D", Money(b31Source.Sum(i => i.VatTotal)));
                writer.WriteAttributeString("O", Money(b31Source.Sum(i => i.VatTotal)));
                writer.WriteEndElement();
            }

            foreach (var invoice in c1)
            foreach (var group in RateGroups(invoice))
            {
                writer.WriteStartElement("C1", Namespace);
                var odb = NormalizeIcDphAny(invoice.CustomerIcDph);
                if (!string.IsNullOrEmpty(odb))
                    writer.WriteAttributeString("Odb", odb);
                writer.WriteAttributeString("FO", CleanNumber(invoice.Number));
                writer.WriteAttributeString(
                    "FP",
                    CleanNumber(string.IsNullOrWhiteSpace(invoice.RelatedInvoiceNumber)
                        ? invoice.Number
                        : invoice.RelatedInvoiceNumber));
                writer.WriteAttributeString("ZR", Money(-group.Base));
                writer.WriteAttributeString("DR", Money(-group.Vat));
                writer.WriteAttributeString("S", RateInt(group.Rate));
                writer.WriteEndElement();
            }

            foreach (var invoice in c2)
            foreach (var group in RateGroups(invoice))
            {
                writer.WriteStartElement("C2", Namespace);
                var dod = NormalizeIcDphAny(invoice.SellerIcDph);
                if (!string.IsNullOrEmpty(dod))
                    writer.WriteAttributeString("Dod", dod);
                writer.WriteAttributeString("FO", CleanNumber(invoice.Number));
                writer.WriteAttributeString(
                    "FP",
                    CleanNumber(string.IsNullOrWhiteSpace(invoice.RelatedInvoiceNumber)
                        ? invoice.Number
                        : invoice.RelatedInvoiceNumber));
                writer.WriteAttributeString("ZR", Money(-group.Base));
                writer.WriteAttributeString("DR", Money(-group.Vat));
                writer.WriteAttributeString("S", RateInt(group.Rate));
                writer.WriteAttributeString("OR", Money(-group.Vat));
                writer.WriteEndElement();
            }

            writer.WriteEndElement(); // Transakcie
            writer.WriteEndElement(); // KVDPH_2025
        });
    }

    private readonly record struct RateLine(decimal Rate, decimal Base, decimal Vat);

    private static IEnumerable<RateLine> RateGroups(Invoice invoice) =>
        invoice.Items
            .GroupBy(i => i.VatRate)
            .OrderBy(g => g.Key)
            .Select(g => new RateLine(g.Key, g.Sum(i => i.Subtotal), g.Sum(i => i.VatAmount)));

    private static List<Invoice> TaxDocs(IReadOnlyList<Invoice> documents, DocumentFlow flow) =>
        documents
            .Where(i => i.Flow == flow)
            .Where(i => i.Status is InvoiceStatus.Issued or InvoiceStatus.Paid or InvoiceStatus.Overdue)
            .Where(i => i.DocumentType is InvoiceDocumentType.Invoice
                or InvoiceDocumentType.CreditNote
                or InvoiceDocumentType.AdvanceTaxDocument)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToList();

    private static string Den(Invoice invoice) =>
        (invoice.DeliveryDate ?? invoice.IssueDate).ToString("yyyy-MM-dd", Inv);

    private static string CleanNumber(string number) =>
        string.Concat(number.Where(c => !char.IsWhiteSpace(c)));

    private static string Money(decimal value) => value.ToString("0.00", Inv);

    private static string RateInt(decimal rate) =>
        ((int)Math.Round(rate, MidpointRounding.AwayFromZero)).ToString(Inv);

    public static string? NormalizeSkIcDph(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var raw = value.Trim().ToUpperInvariant().Replace(" ", "", StringComparison.Ordinal);
        if (raw.StartsWith("SK", StringComparison.Ordinal) && raw.Length == 12 && raw[2..].All(char.IsDigit))
            return raw;
        if (raw.Length == 10 && raw.All(char.IsDigit))
            return "SK" + raw;
        return null;
    }

    private static string? NormalizeIcDphAny(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var raw = value.Trim().ToUpperInvariant().Replace(" ", "", StringComparison.Ordinal);
        var sk = NormalizeSkIcDph(raw);
        if (sk is not null)
            return sk;
        return raw.Length is >= 4 and <= 14 ? raw : null;
    }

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
