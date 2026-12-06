using System.Text;
using System.Xml.Linq;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Exports;

namespace Fakturio.Api.Tests;

public class EdaneKvXmlTests
{
    [Fact]
    public void Edane_kv_uses_official_root_and_a1_attributes()
    {
        var company = new CompanySettings
        {
            Name = "Demo s.r.o.",
            Ico = "12345679",
            Dic = "1234567890",
            IcDph = "SK1234567890",
            City = "Bratislava",
            Country = "SK",
            IsVatPayer = true,
        };

        var item = new InvoiceItem
        {
            Description = "Služba",
            Quantity = 1,
            UnitPrice = 100m,
            VatRate = 23m,
        };
        var invoice = new Invoice
        {
            Number = "FA2026001",
            DocumentType = InvoiceDocumentType.Invoice,
            Flow = DocumentFlow.Issued,
            Status = InvoiceStatus.Issued,
            IssueDate = new DateOnly(2026, 3, 10),
            DeliveryDate = new DateOnly(2026, 3, 10),
            CustomerName = "Odberateľ",
            CustomerIcDph = "SK9988776655",
            CustomerCountry = "SK",
            SellerIsVatPayer = true,
            Items = [item],
            Subtotal = item.Subtotal,
            VatTotal = item.VatAmount,
            Total = item.Total,
        };

        var xml = Encoding.UTF8.GetString(EdaneKvXml.KontrolnyVykaz(company, [invoice], 2026, 3));
        var doc = XDocument.Parse(xml);
        XNamespace ns = EdaneKvXml.Namespace;

        Assert.Equal("KVDPH_2025", doc.Root?.Name.LocalName);
        Assert.Equal(ns, doc.Root?.Name.Namespace);
        var a1 = doc.Root?.Element(ns + "Transakcie")?.Element(ns + "A1");
        Assert.NotNull(a1);
        Assert.Equal("SK9988776655", a1.Attribute("Odb")?.Value);
        Assert.Equal("FA2026001", a1.Attribute("F")?.Value);
        Assert.Equal("2026-03-10", a1.Attribute("Den")?.Value);
        Assert.Equal("100.00", a1.Attribute("Z")?.Value);
        Assert.Equal("23.00", a1.Attribute("D")?.Value);
        Assert.Equal("23", a1.Attribute("S")?.Value);
    }

    [Fact]
    public void Edane_kv_includes_advance_tax_document_in_a1()
    {
        var company = new CompanySettings
        {
            Name = "Demo",
            IcDph = "SK1234567890",
            City = "KE",
            Country = "SK",
        };

        var item = new InvoiceItem
        {
            Description = "Záloha",
            Quantity = 1,
            UnitPrice = 50m,
            VatRate = 23m,
        };
        var advance = new Invoice
        {
            Number = "DD2026001",
            DocumentType = InvoiceDocumentType.AdvanceTaxDocument,
            Flow = DocumentFlow.Issued,
            Status = InvoiceStatus.Paid,
            IssueDate = new DateOnly(2026, 4, 1),
            DeliveryDate = new DateOnly(2026, 4, 1),
            CustomerName = "Klient",
            CustomerIcDph = "SK1111111111",
            CustomerCountry = "SK",
            SellerIsVatPayer = true,
            Items = [item],
            Subtotal = item.Subtotal,
            VatTotal = item.VatAmount,
            Total = item.Total,
        };

        var xml = Encoding.UTF8.GetString(EdaneKvXml.KontrolnyVykaz(company, [advance], 2026, 4));
        Assert.Contains("DD2026001", xml, StringComparison.Ordinal);
        Assert.Contains("A1", xml, StringComparison.Ordinal);
    }
}
