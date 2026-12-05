using System.Text;
using System.Xml.Linq;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Exports;

namespace Fakturio.Api.Tests;

public class SkVatXmlTests
{
    [Fact]
    public void Kontrolny_vykaz_lists_oss_b2c_eu_supplies()
    {
        var company = Company();
        var oss = Invoice(
            number: "FA-OSS",
            customerCountry: "DE",
            customerIcDph: null,
            vatRate: 19m,
            unitPrice: 100m);
        var domestic = Invoice(
            number: "FA-SK",
            customerCountry: "SK",
            customerIcDph: "SK1234567890",
            vatRate: 23m,
            unitPrice: 50m);

        var xml = Encoding.UTF8.GetString(SkVatXml.KontrolnyVykaz(company, [oss, domestic], 2026, 11));
        var doc = XDocument.Parse(xml);
        XNamespace ns = "urn:fakturio:sk:kv-dph:1";

        Assert.NotNull(doc.Root);
        Assert.Equal("KontrolnyVykaz", doc.Root.Name.LocalName);
        var ossNode = doc.Root.Element(ns + "OSS");
        Assert.NotNull(ossNode);
        var countries = ossNode.Elements(ns + "Krajina").ToList();
        Assert.Single(countries);
        Assert.Equal("DE", countries[0].Element(ns + "Kod")?.Value);
        Assert.Equal("19.00", countries[0].Element(ns + "Sadzba")?.Value);
        Assert.Equal("100.00", countries[0].Element(ns + "Zaklad")?.Value);
        Assert.Equal("19.00", countries[0].Element(ns + "Dan")?.Value);
    }

    [Fact]
    public void Suhrnny_vykaz_uses_company_rate_for_zero_vat_reverse_charge()
    {
        var company = Company();
        company.DefaultVatRate = 23m;
        var invoice = ReverseCharge(unitPrice: 150m);

        var xml = Encoding.UTF8.GetString(SkVatXml.SuhrnnyVykaz(company, [invoice], 2026, 11, 23m));
        var doc = XDocument.Parse(xml);
        XNamespace ns = "urn:fakturio:sk:sv-dph:1";
        var buyer = doc.Root?.Element(ns + "Odberatelia")?.Element(ns + "Odberatel");
        Assert.NotNull(buyer);
        Assert.Equal("CZ12345678", buyer.Element(ns + "IcDph")?.Value);
        Assert.Equal("CZ", buyer.Element(ns + "Krajina")?.Value);
        Assert.Equal("23.00", buyer.Element(ns + "ReferencnaSadzba")?.Value);
        Assert.Equal("predvolena_sadzba_firmy", buyer.Element(ns + "ReferencnaSadzbaZdroj")?.Value);
        Assert.Equal("150.00", buyer.Element(ns + "Suma")?.Value);
    }

    [Fact]
    public void Suhrnny_vykaz_skips_domestic_and_oss_sales()
    {
        var company = Company();
        var domestic = Invoice("FA-SK", "SK", "SK1234567890", 23m, 80m);
        var oss = Invoice("FA-OSS", "DE", null, 19m, 40m);

        var xml = Encoding.UTF8.GetString(SkVatXml.SuhrnnyVykaz(company, [domestic, oss], 2026, 11, 23m));
        var doc = XDocument.Parse(xml);
        XNamespace ns = "urn:fakturio:sk:sv-dph:1";
        var buyers = doc.Root?.Element(ns + "Odberatelia")?.Elements(ns + "Odberatel") ?? [];
        Assert.Empty(buyers);
    }

    private static CompanySettings Company() => new()
    {
        Name = "Demo s.r.o.",
        Ico = "12345679",
        Dic = "1234567890",
        IcDph = "SK1234567890",
        DefaultVatRate = 23m,
    };

    private static Invoice Invoice(
        string number,
        string customerCountry,
        string? customerIcDph,
        decimal vatRate,
        decimal unitPrice)
    {
        var item = new InvoiceItem
        {
            Description = "Service",
            Quantity = 1,
            UnitPrice = unitPrice,
            VatRate = vatRate,
        };
        return new Invoice
        {
            Number = number,
            Flow = DocumentFlow.Issued,
            DocumentType = InvoiceDocumentType.Invoice,
            Status = InvoiceStatus.Issued,
            IssueDate = new DateOnly(2026, 11, 10),
            DeliveryDate = new DateOnly(2026, 11, 10),
            DueDate = new DateOnly(2026, 11, 24),
            SellerIsVatPayer = true,
            SellerCountry = "SK",
            CustomerCountry = customerCountry,
            CustomerIcDph = customerIcDph,
            CustomerName = "Buyer",
            Subtotal = item.Subtotal,
            VatTotal = item.VatAmount,
            Total = item.Total,
            Items = [item],
        };
    }

    private static Invoice ReverseCharge(decimal unitPrice)
    {
        var invoice = Invoice("FA-RC", "CZ", "CZ12345678", 0m, unitPrice);
        invoice.VatTotal = 0m;
        invoice.Total = invoice.Subtotal;
        return invoice;
    }
}
