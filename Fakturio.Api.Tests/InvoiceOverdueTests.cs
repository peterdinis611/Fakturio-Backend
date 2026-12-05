using Fakturio.Api.Mapping;
using Fakturio.Api.Models;

namespace Fakturio.Api.Tests;

public class InvoiceOverdueTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    [Fact]
    public void Unpaid_past_due_is_overdue()
    {
        var invoice = Issued(due: Today.AddDays(-1), amountPaid: 0m, total: 100m);
        Assert.True(InvoiceMapper.IsOverdue(invoice, Today));
        Assert.Equal(100m, InvoiceMapper.OpenAmount(invoice));
    }

    [Fact]
    public void Partial_payment_past_due_stays_overdue_with_open_balance()
    {
        var invoice = Issued(due: Today.AddDays(-10), amountPaid: 40m, total: 100m);
        Assert.True(InvoiceMapper.IsOverdue(invoice, Today));
        Assert.Equal(60m, InvoiceMapper.OpenAmount(invoice));
    }

    [Fact]
    public void Fully_settled_without_PaidAt_is_not_overdue()
    {
        // AmountPaid covers Total; PaidAt may lag until ledger settles.
        var invoice = Issued(due: Today.AddDays(-5), amountPaid: 100m, total: 100m);
        Assert.False(InvoiceMapper.IsOverdue(invoice, Today));
        Assert.Equal(0m, InvoiceMapper.OpenAmount(invoice));
    }

    [Fact]
    public void Future_due_is_not_overdue_even_when_unpaid()
    {
        var invoice = Issued(due: Today.AddDays(3), amountPaid: 0m, total: 80m);
        Assert.False(InvoiceMapper.IsOverdue(invoice, Today));
    }

    [Fact]
    public void Reminder_item_exposes_outstanding_not_gross_total()
    {
        var invoice = Issued(due: Today.AddDays(-2), amountPaid: 25m, total: 100m);
        var reminder = InvoiceMapper.ToReminderItem(invoice, Today);
        Assert.Equal(100m, reminder.Total);
        Assert.Equal(25m, reminder.AmountPaid);
        Assert.Equal(75m, reminder.AmountOutstanding);
        Assert.True(reminder.IsOverdue);
    }

    private static Invoice Issued(DateOnly due, decimal amountPaid, decimal total) => new()
    {
        DocumentType = InvoiceDocumentType.Invoice,
        Status = InvoiceStatus.Issued,
        IssueDate = due.AddDays(-14),
        DueDate = due,
        Total = total,
        AmountPaid = amountPaid,
        Currency = "EUR",
        Number = "FA-TEST",
        CustomerName = "Test",
    };
}
