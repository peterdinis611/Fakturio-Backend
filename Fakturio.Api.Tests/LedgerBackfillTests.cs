using Fakturio.Api.Data;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Payments;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Tests;

public class LedgerBackfillTests
{
    [Fact]
    public async Task Inserts_payment_row_for_paid_invoice_without_ledger()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        var userId = Guid.NewGuid();
        var companyId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var invoiceId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        await using (var db = new AppDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            db.Users.Add(new AppUser
            {
                Id = userId,
                Email = "backfill@example.com",
                PasswordHash = "x",
            });
            db.CompanySettings.Add(new CompanySettings
            {
                Id = companyId,
                UserId = userId,
                Name = "Backfill Co",
            });
            db.Customers.Add(new Customer
            {
                Id = customerId,
                CompanyId = companyId,
                Name = "Buyer",
            });
            db.Invoices.Add(new Invoice
            {
                Id = invoiceId,
                CompanyId = companyId,
                CustomerId = customerId,
                Number = "FA-OLD",
                Status = InvoiceStatus.Paid,
                DocumentType = InvoiceDocumentType.Invoice,
                IssueDate = new DateOnly(2026, 1, 5),
                DueDate = new DateOnly(2026, 1, 19),
                PaidAt = new DateOnly(2026, 1, 18),
                CustomerName = "Buyer",
                Currency = "EUR",
                Total = 123.45m,
                AmountPaid = 123.45m,
                VariableSymbol = "2026001",
            });
            await db.SaveChangesAsync();
        }

        await using (var db = new AppDbContext(options))
        {
            await LedgerBackfill.ApplyAsync(db);
            var payments = await db.InvoicePayments.ToListAsync();
            Assert.Single(payments);
            Assert.Equal(invoiceId, payments[0].InvoiceId);
            Assert.Equal(123.45m, payments[0].Amount);
            Assert.Equal("backfill", payments[0].Source);
            Assert.Equal(1m, payments[0].UnitsPerEur);
            Assert.Equal(0m, payments[0].FxDifferenceEur);
        }

        await using (var db = new AppDbContext(options))
        {
            await LedgerBackfill.ApplyAsync(db);
            Assert.Equal(1, await db.InvoicePayments.CountAsync());
        }
    }
}
