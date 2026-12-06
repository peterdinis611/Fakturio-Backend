using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Mapping;

public static class InvoiceMapper
{
    public static InvoiceListItemResponse ToListItem(Invoice i, DateOnly today) => new(
        i.Id,
        i.Number,
        i.DocumentType,
        i.Flow,
        i.Status,
        i.CustomerId,
        i.CustomerName,
        i.IssueDate,
        i.DueDate,
        i.PaidAt,
        i.Currency,
        i.Total,
        IsOverdue(i, today),
        DaysUntilDue(i, today),
        i.RelatedInvoiceId,
        i.RelatedInvoiceNumber,
        i.CreatedAt,
        i.AmountPaid,
        OpenAmount(i)
    );

    public static InvoiceResponse ToResponse(Invoice i, DateOnly? today = null)
    {
        today ??= DateOnly.FromDateTime(DateTime.UtcNow);
        return new(
            i.Id,
            i.Number,
            i.DocumentType,
            i.Flow,
            i.Status,
            i.CustomerId,
            new InvoicePartyResponse(
                i.CustomerName,
                i.CustomerIco,
                i.CustomerDic,
                i.CustomerIcDph,
                i.CustomerEmail,
                i.CustomerStreet,
                i.CustomerCity,
                i.CustomerPostalCode,
                i.CustomerCountry
            ),
            string.IsNullOrWhiteSpace(i.SellerName)
                ? null
                : new InvoicePartyResponse(
                    i.SellerName,
                    i.SellerIco,
                    i.SellerDic,
                    i.SellerIsVatPayer ? i.SellerIcDph : null,
                    null,
                    i.SellerStreet,
                    i.SellerCity,
                    i.SellerPostalCode,
                    i.SellerCountry
                ),
            i.SellerIsVatPayer,
            i.IssueDate,
            i.DueDate,
            i.DeliveryDate,
            i.PaidAt,
            i.CancelReason,
            i.CancelledAt,
            i.LastReminderSentAt,
            i.ReminderCount,
            i.Currency,
            i.VariableSymbol,
            i.ConstantSymbol,
            i.SpecificSymbol,
            i.PaymentMethod,
            i.BankIban,
            i.BankBic,
            i.Notes,
            i.RelatedInvoiceId,
            i.RelatedInvoiceNumber,
            i.Subtotal,
            i.VatTotal,
            i.Total,
            IsOverdue(i, today.Value),
            DaysUntilDue(i, today.Value),
            i.CreatedAt,
            i.UpdatedAt,
            InvoiceLegalTexts.IsReverseCharge(i),
            i.Items
                .OrderBy(item => item.SortOrder)
                .Select(item => new InvoiceItemResponse(
                    item.Id,
                    item.Description,
                    item.Unit,
                    item.Quantity,
                    item.UnitPrice,
                    item.VatRate,
                    item.Subtotal,
                    item.VatAmount,
                    item.Total,
                    item.SortOrder
                ))
                .ToList(),
            i.AmountPaid,
            OpenAmount(i),
            i.FxDifferenceEur
        );
    }

    public static InvoiceReminderItemResponse ToReminderItem(Invoice i, DateOnly today) => new(
        i.Id,
        i.Number,
        i.DocumentType,
        i.Status,
        i.CustomerId,
        i.CustomerName,
        i.CustomerEmail,
        i.IssueDate,
        i.DueDate,
        i.Currency,
        i.Total,
        i.AmountPaid,
        OpenAmount(i),
        IsOverdue(i, today),
        i.DueDate.DayNumber - today.DayNumber,
        i.ReminderCount,
        i.LastReminderSentAt
    );

    public static InvoiceStatusResponse ToStatusResponse(Invoice i) => new(
        i.Id,
        i.Number,
        i.DocumentType,
        i.Status,
        i.PaidAt,
        i.CancelReason,
        i.CancelledAt,
        i.AmountPaid,
        OpenAmount(i)
    );

    public static decimal OpenAmount(Invoice i)
    {
        var open = Math.Round(i.Total - i.AmountPaid, 2, MidpointRounding.AwayFromZero);
        return open < 0 ? 0 : open;
    }

    public static decimal SignedOpen(Invoice i)
    {
        var open = OpenAmount(i);
        return i.DocumentType == InvoiceDocumentType.CreditNote ? -open : open;
    }

    public static decimal SignedSettled(Invoice i)
    {
        var settled = i.AmountPaid;
        return i.DocumentType == InvoiceDocumentType.CreditNote ? -Math.Abs(settled) : settled;
    }

    public static bool IsOverdue(Invoice i, DateOnly today) =>
        i.DocumentType == InvoiceDocumentType.Invoice
        && i.Status is InvoiceStatus.Issued or InvoiceStatus.Overdue
        && i.DueDate < today
        && OpenAmount(i) > 0.005m;

    public static int? DaysUntilDue(Invoice i, DateOnly today)
    {
        if (i.Status is InvoiceStatus.Paid or InvoiceStatus.Cancelled or InvoiceStatus.Draft)
            return null;

        return i.DueDate.DayNumber - today.DayNumber;
    }

    /// <summary>Revenue sign: credit notes reduce totals; proformas are excluded by callers.</summary>
    public static decimal SignedTotal(Invoice i) =>
        i.DocumentType == InvoiceDocumentType.CreditNote ? -Math.Abs(i.Total) : i.Total;

    public static bool CountsInRevenue(Invoice i) =>
        i.Flow == DocumentFlow.Issued
        && CountsTowardRevenue(i.DocumentType)
        && i.Status is not InvoiceStatus.Cancelled and not InvoiceStatus.Draft;

    public static void ApplyCustomerSnapshot(Invoice invoice, Customer customer)
    {
        invoice.CustomerId = customer.Id;
        invoice.CustomerName = customer.Name;
        invoice.CustomerIco = customer.Ico;
        invoice.CustomerDic = customer.Dic;
        invoice.CustomerIcDph = customer.IcDph;
        invoice.CustomerEmail = customer.Email;
        invoice.CustomerStreet = customer.Street;
        invoice.CustomerCity = customer.City;
        invoice.CustomerPostalCode = customer.PostalCode;
        invoice.CustomerCountry = customer.Country;
    }

    public static void ApplySellerSnapshot(Invoice invoice, CompanySettings? company)
    {
        if (company is null || string.IsNullOrWhiteSpace(company.Name))
            return;

        invoice.SellerName = company.Name;
        invoice.SellerIco = company.Ico;
        invoice.SellerDic = company.Dic;
        invoice.SellerIsVatPayer = company.IsVatPayer;
        invoice.SellerIcDph = company.IsVatPayer ? company.IcDph : null;
        invoice.SellerStreet = company.Street;
        invoice.SellerCity = company.City;
        invoice.SellerPostalCode = company.PostalCode;
        invoice.SellerCountry = company.Country;
    }

    /// <summary>
    /// Received (expense) docs: supplier is the seller, our company is the buyer (customer fields).
    /// UI still picks the counterparty via CustomerId; we remap snapshots for PDF/legal roles.
    /// </summary>
    public static void ApplyReceivedPartySnapshots(
        Invoice invoice,
        CompanySettings? company,
        Customer supplier)
    {
        invoice.SellerName = supplier.Name;
        invoice.SellerIco = supplier.Ico;
        invoice.SellerDic = supplier.Dic;
        invoice.SellerIsVatPayer = !string.IsNullOrWhiteSpace(supplier.IcDph);
        invoice.SellerIcDph = supplier.IcDph;
        invoice.SellerStreet = supplier.Street;
        invoice.SellerCity = supplier.City;
        invoice.SellerPostalCode = supplier.PostalCode;
        invoice.SellerCountry = supplier.Country;

        if (company is null || string.IsNullOrWhiteSpace(company.Name))
            return;

        invoice.CustomerName = company.Name;
        invoice.CustomerIco = company.Ico;
        invoice.CustomerDic = company.Dic;
        invoice.CustomerIcDph = company.IsVatPayer ? company.IcDph : null;
        invoice.CustomerEmail = company.Email;
        invoice.CustomerStreet = company.Street;
        invoice.CustomerCity = company.City;
        invoice.CustomerPostalCode = company.PostalCode;
        invoice.CustomerCountry = company.Country;
    }

    public static void ReplaceItems(
        Invoice invoice,
        IReadOnlyList<CreateInvoiceItemRequest> items,
        decimal defaultVatRate,
        bool forceZeroVat = false)
    {
        invoice.Items.Clear();
        var order = 0;
        foreach (var item in items)
        {
            invoice.Items.Add(new InvoiceItem
            {
                Description = item.Description.Trim(),
                Unit = string.IsNullOrWhiteSpace(item.Unit) ? "ks" : item.Unit.Trim(),
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                VatRate = forceZeroVat ? 0m : item.VatRate ?? defaultVatRate,
                SortOrder = order++
            });
        }
    }

    public static string DocumentTypeLabel(InvoiceDocumentType type) => type switch
    {
        InvoiceDocumentType.Proforma => "Zálohová faktúra",
        InvoiceDocumentType.CreditNote => "Dobropis",
        InvoiceDocumentType.Quote => "Cenová ponuka",
        InvoiceDocumentType.DeliveryNote => "Dodací list",
        InvoiceDocumentType.SalesOrder => "Objednávka",
        InvoiceDocumentType.AdvanceTaxDocument => "Daňový doklad k zálohovej platbe",
        _ => "Faktúra"
    };

    /// <summary>
    /// Tax / revenue documents only (excludes proforma, quotes, delivery, orders).
    /// Prefer this array with <c>Contains</c> inside EF <c>IQueryable</c> filters —
    /// instance method calls are not translated to SQL.
    /// </summary>
    public static readonly InvoiceDocumentType[] RevenueDocumentTypes =
    [
        InvoiceDocumentType.Invoice,
        InvoiceDocumentType.CreditNote,
        InvoiceDocumentType.AdvanceTaxDocument,
    ];

    /// <summary>Tax / revenue documents only (excludes proforma, quotes, delivery, orders).</summary>
    public static bool CountsTowardRevenue(InvoiceDocumentType type) =>
        RevenueDocumentTypes.Contains(type);
}
