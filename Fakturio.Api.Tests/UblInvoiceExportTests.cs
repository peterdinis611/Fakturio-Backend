using Fakturio.Api.Models;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Tests;

public class UblInvoiceExportTests
{
    [Fact]
    public void Build_invoice_contains_en16931_profile_and_totals()
    {
        var invoice = SampleInvoice();
        var xml = UblInvoiceExport.Build(invoice);

        Assert.Contains(UblInvoiceExport.CustomizationId, xml);
        Assert.Contains(UblInvoiceExport.ProfileId, xml);
        Assert.Contains("FA-2026-0001", xml);
        Assert.Contains("InvoiceTypeCode", xml);
        Assert.Contains("380", xml);
        Assert.Contains("121.00", xml);
    }

    [Fact]
    public void Validate_blocks_draft()
    {
        var invoice = SampleInvoice();
        invoice.Status = InvoiceStatus.Draft;
        var result = UblInvoiceValidator.Validate(invoice);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "status");
    }

    [Fact]
    public void B2G_hints_for_public_sector_name()
    {
        var customer = new Customer { Name = "Ministerstvo financií SR", IsPublicSector = false };
        var hints = UblInvoiceValidator.B2GHints(customer, null);
        Assert.NotEmpty(hints);
        Assert.Contains(hints, h => h.Code == "b2g");
    }

    private static Invoice SampleInvoice() => new()
    {
        Number = "FA-2026-0001",
        Status = InvoiceStatus.Issued,
        DocumentType = InvoiceDocumentType.Invoice,
        IssueDate = new DateOnly(2026, 3, 1),
        DueDate = new DateOnly(2026, 3, 15),
        Currency = "EUR",
        SellerName = "Dodávateľ s.r.o.",
        SellerIco = "12345678",
        SellerIcDph = "SK1234567890",
        SellerIsVatPayer = true,
        SellerStreet = "Hlavná 1",
        SellerCity = "Bratislava",
        SellerPostalCode = "81101",
        SellerCountry = "SK",
        CustomerName = "Odberateľ a.s.",
        CustomerIco = "87654321",
        CustomerStreet = "Vedľajšia 2",
        CustomerCity = "Košice",
        CustomerPostalCode = "04001",
        CustomerCountry = "SK",
        Subtotal = 100m,
        VatTotal = 21m,
        Total = 121m,
        BankIban = "SK3112000000198742637541",
        VariableSymbol = "20260001",
        Items =
        [
            new InvoiceItem
            {
                Description = "Služba",
                Unit = "ks",
                Quantity = 1,
                UnitPrice = 100m,
                VatRate = 21m,
                Subtotal = 100m,
                VatAmount = 21m,
                Total = 121m,
                SortOrder = 0,
            },
        ],
    };
}
