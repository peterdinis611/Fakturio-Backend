using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Payments;
using Fakturio.Api.Tests.TestHelpers;

namespace Fakturio.Api.Tests;

public class FxDifferenceTests
{
    [Fact]
    public void Gain_when_foreign_currency_strengthens()
    {
        // 100 USD. Issue: 1.10 USD/EUR → 90.91 EUR. Payment: 1.00 USD/EUR → 100 EUR. Gain 9.09.
        var diff = FxDifference.InEur(100m, 1.10m, 1.00m);
        Assert.Equal(9.09m, diff);
    }

    [Fact]
    public void Eur_rates_of_one_have_no_difference()
    {
        Assert.Equal(0m, FxDifference.InEur(80m, 1m, 1m));
    }

    [Fact]
    public void Missing_rate_returns_null()
    {
        Assert.Null(FxDifference.InEur(50m, null, 1.1m));
        Assert.Null(FxDifference.InEur(50m, 1.1m, null));
        Assert.Null(FxDifference.InEur(50m, 0m, 1.1m));
    }
}

[Collection(ApiFactoryCollection.Name)]
public class LedgerChainPeriodTests
{
    private readonly FakturioApiFactory _factory;

    public LedgerChainPeriodTests(FakturioApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Partial_payment_then_remainder_marks_invoice_paid()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);
        var invoice = await CreateIssuedAsync(client, 200m);
        var half = Math.Round(invoice.Total / 2m, 2, MidpointRounding.AwayFromZero);

        var first = await client.PostAsJsonAsync(
            $"/api/invoices/{invoice.Id}/payments",
            new RecordPaymentRequest(half, DateOnly.FromDateTime(DateTime.UtcNow), invoice.VariableSymbol, null, "Nordic", "manual"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var partial = await first.Content.ReadFromJsonAsync<RecordPaymentResponse>(TestJson.Options);
        Assert.NotNull(partial);
        Assert.Equal(invoice.Total - half, partial.AmountOutstanding);
        Assert.Equal(InvoiceStatus.Issued, partial.Invoice.Status);
        Assert.Equal(0m, partial.Payment.FxDifferenceEur);

        var second = await client.PostAsJsonAsync(
            $"/api/invoices/{invoice.Id}/pay",
            new MarkInvoicePaidRequest(DateOnly.FromDateTime(DateTime.UtcNow)));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var paid = await second.Content.ReadFromJsonAsync<InvoiceStatusResponse>(TestJson.Options);
        Assert.NotNull(paid);
        Assert.Equal(InvoiceStatus.Paid, paid.Status);
        Assert.Equal(0m, paid.AmountOutstanding);

        var rows = await client.GetFromJsonAsync<List<InvoicePaymentResponse>>(
            $"/api/invoices/{invoice.Id}/payments",
            TestJson.Options);
        Assert.NotNull(rows);
        Assert.Equal(2, rows.Count);
        Assert.Equal(invoice.Total, rows.Sum(r => r.Amount));
    }

    [Fact]
    public async Task Overpayment_becomes_unallocated_credit()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);
        var invoice = await CreateIssuedAsync(client, 200m);

        var res = await client.PostAsJsonAsync(
            $"/api/invoices/{invoice.Id}/payments",
            new RecordPaymentRequest(invoice.Total + 50m, DateOnly.FromDateTime(DateTime.UtcNow), null, null, null, "manual"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<RecordPaymentResponse>(TestJson.Options);
        Assert.NotNull(body);
        Assert.Equal(InvoiceStatus.Paid, body.Invoice.Status);
        Assert.NotNull(body.Overpayment);
        Assert.Equal(50m, body.Overpayment.Amount);
        Assert.True(body.Overpayment.Unallocated);

        var credits = await client.GetFromJsonAsync<List<InvoicePaymentResponse>>("/api/payments", TestJson.Options);
        Assert.NotNull(credits);
        Assert.Contains(credits, c => c.Id == body.Overpayment.Id && c.Amount == 50m);
    }

    [Fact]
    public async Task Quote_converts_to_invoice_keeping_the_source_link()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);
        var quote = await CreateIssuedAsync(client, 90m, InvoiceDocumentType.Quote);

        var res = await client.PostAsJsonAsync(
            $"/api/invoices/{quote.Id}/convert",
            new ConvertDocumentRequest(InvoiceDocumentType.Invoice, null, null, null));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var invoice = await res.Content.ReadFromJsonAsync<InvoiceResponse>(TestJson.Options);
        Assert.NotNull(invoice);
        Assert.Equal(InvoiceDocumentType.Invoice, invoice.DocumentType);
        Assert.Equal(quote.Id, invoice.RelatedInvoiceId);
        Assert.Equal(quote.Number, invoice.RelatedInvoiceNumber);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public async Task Member_cannot_delete_invoices_or_edit_company()
    {
        var owner = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(owner);
        var draft = await CreateIssuedAsync(owner, 40m, InvoiceDocumentType.Invoice, InvoiceStatus.Draft);

        var email = $"member-{Guid.NewGuid():N}@example.com";
        var inviteRes = await owner.PostAsJsonAsync(
            "/api/company/invites",
            new CreateCompanyInviteRequest(email, "Member"));
        Assert.Equal(HttpStatusCode.Created, inviteRes.StatusCode);
        var invite = await inviteRes.Content.ReadFromJsonAsync<CompanyInviteResponse>(TestJson.Options);
        Assert.NotNull(invite);
        var token = invite.AcceptPath!.Split('/').Last();

        var member = _factory.CreateClient();
        var accept = await member.PostAsJsonAsync(
            $"/api/invites/{token}/accept",
            new AcceptCompanyInviteRequest(token, "Test1234!", "Team", "Member"));
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        var auth = await accept.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options);
        Assert.NotNull(auth);
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var delete = await member.DeleteAsync($"/api/invoices/{draft.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);

        var settings = await member.PatchAsJsonAsync(
            "/api/company/defaults",
            new UpdateCompanyDefaultsRequest(21, 23m, "EUR", null, null, null, "bank_transfer", null, null, null, null));
        Assert.Equal(HttpStatusCode.Forbidden, settings.StatusCode);

        var created = await member.PostAsJsonAsync("/api/invoices", InvoiceRequest(55m, InvoiceDocumentType.Invoice, InvoiceStatus.Draft));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    [Fact]
    public async Task Locked_period_blocks_amount_changes_and_allows_credit_note_and_cancel()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);

        var issued = await CreateIssuedAsync(
            client,
            110m,
            issueDate: new DateOnly(2026, 1, 15));
        var draft = await CreateIssuedAsync(
            client,
            30m,
            status: InvoiceStatus.Draft,
            issueDate: new DateOnly(2026, 1, 20));

        var lockRes = await client.PutAsJsonAsync(
            "/api/company/period-lock",
            new SetPeriodLockRequest(new DateOnly(2026, 1, 31)));
        Assert.Equal(HttpStatusCode.OK, lockRes.StatusCode);

        var blocked = await client.PostAsJsonAsync(
            "/api/invoices",
            InvoiceRequest(10m, InvoiceDocumentType.Invoice, InvoiceStatus.Issued, new DateOnly(2026, 1, 10)));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var update = await client.PutAsJsonAsync(
            $"/api/invoices/{draft.Id}",
            new UpdateInvoiceRequest(
                DemoAuth.DemoCustomerStudioId,
                new DateOnly(2026, 1, 20),
                new DateOnly(2026, 1, 31),
                null,
                "EUR",
                null, null, null, null, null, null,
                "blocked",
                [new CreateInvoiceItemRequest("Changed", "ks", 1, 30m, 23m)]));
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);

        var credit = await client.PostAsJsonAsync(
            $"/api/invoices/{issued.Id}/credit-note",
            new CreateCreditNoteRequest(DateOnly.FromDateTime(DateTime.UtcNow), null, "oprava", null));
        Assert.Equal(HttpStatusCode.Created, credit.StatusCode);

        var cancel = await client.PostAsJsonAsync(
            $"/api/invoices/{draft.Id}/cancel",
            new CancelInvoiceRequest("storno v uzamknutom obdobi"));
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var month = issued.IssueDate.Month;
        var year = issued.IssueDate.Year;
        var kv = await client.GetAsync($"/api/exports/kontrolny-vykaz.xml?year={year}&month={month}");
        Assert.True(kv.IsSuccessStatusCode, await kv.Content.ReadAsStringAsync());
        var xml = await kv.Content.ReadAsStringAsync();
        Assert.Contains(issued.Number, xml);
        Assert.Contains("KontrolnyVykaz", xml);

        var sv = await client.GetAsync($"/api/exports/suhrnny-vykaz.xml?year={year}&month={month}");
        Assert.Equal(HttpStatusCode.OK, sv.StatusCode);
        Assert.Contains("SuhrnnyVykaz", await sv.Content.ReadAsStringAsync());

        var unlock = await client.DeleteAsync("/api/company/period-lock");
        Assert.Equal(HttpStatusCode.OK, unlock.StatusCode);
    }

    [Fact]
    public async Task Partial_payment_keeps_open_balance_and_reminder_fields()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);
        var pastDue = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-20);
        var invoice = await CreateIssuedAsync(client, 100m, issueDate: pastDue.AddDays(-14));
        // Issued invoices keep the due date from create; make the document overdue by sync when DueDate < today.
        // CreateIssued uses issue+14 as due — for past issue that due is still past.
        var half = Math.Round(invoice.Total / 2m, 2, MidpointRounding.AwayFromZero);
        var pay = await client.PostAsJsonAsync(
            $"/api/invoices/{invoice.Id}/payments",
            new RecordPaymentRequest(half, DateOnly.FromDateTime(DateTime.UtcNow), null, null, null, "manual"));
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);
        var recorded = await pay.Content.ReadFromJsonAsync<RecordPaymentResponse>(TestJson.Options);
        Assert.NotNull(recorded);
        Assert.Equal(half, recorded.Invoice.AmountPaid);
        Assert.Equal(invoice.Total - half, recorded.AmountOutstanding);
        Assert.Equal(InvoiceStatus.Issued, recorded.Invoice.Status);

        await client.PostAsync("/api/invoices/sync-overdue", null);
        var reminders = await client.GetFromJsonAsync<List<InvoiceReminderItemResponse>>(
            "/api/invoices/reminders?withinDays=90&onlyOverdue=true",
            TestJson.Options);
        Assert.NotNull(reminders);
        var row = Assert.Single(reminders, r => r.Id == invoice.Id);
        Assert.Equal(half, row.AmountPaid);
        Assert.Equal(invoice.Total - half, row.AmountOutstanding);
        Assert.True(row.IsOverdue);
    }

    [Fact]
    public async Task Fx_pending_list_is_empty_for_eur_payments()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);
        var invoice = await CreateIssuedAsync(client, 55m);
        var pay = await client.PostAsJsonAsync(
            $"/api/invoices/{invoice.Id}/payments",
            new RecordPaymentRequest(invoice.Total, DateOnly.FromDateTime(DateTime.UtcNow), null, null, null, "manual"));
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);

        var pending = await client.GetFromJsonAsync<List<InvoicePaymentResponse>>(
            "/api/payments/fx-pending",
            TestJson.Options);
        Assert.NotNull(pending);
        Assert.DoesNotContain(pending, p => p.InvoiceId == invoice.Id);
    }

    [Fact]
    public async Task Kontrolny_vykaz_contains_oss_section()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);
        var now = DateOnly.FromDateTime(DateTime.UtcNow);
        var kv = await client.GetAsync($"/api/exports/kontrolny-vykaz.xml?year={now.Year}&month={now.Month}");
        Assert.True(kv.IsSuccessStatusCode, await kv.Content.ReadAsStringAsync());
        var xml = await kv.Content.ReadAsStringAsync();
        Assert.Contains("KontrolnyVykaz", xml);
        Assert.Contains("<OSS", xml);
    }

    private static async Task<InvoiceResponse> CreateIssuedAsync(
        HttpClient client,
        decimal unitPrice,
        InvoiceDocumentType type = InvoiceDocumentType.Invoice,
        InvoiceStatus status = InvoiceStatus.Issued,
        DateOnly? issueDate = null)
    {
        var res = await client.PostAsJsonAsync("/api/invoices", InvoiceRequest(unitPrice, type, status, issueDate));
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        var invoice = await res.Content.ReadFromJsonAsync<InvoiceResponse>(TestJson.Options);
        Assert.NotNull(invoice);
        return invoice;
    }

    private static CreateInvoiceRequest InvoiceRequest(
        decimal unitPrice,
        InvoiceDocumentType type,
        InvoiceStatus status,
        DateOnly? issueDate = null)
    {
        var issued = issueDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        return new CreateInvoiceRequest(
            DemoAuth.DemoCustomerStudioId,
            issued,
            issued.AddDays(14),
            null,
            "EUR",
            null, null, null,
            "bank_transfer",
            null, null,
            null,
            status,
            type,
            DocumentFlow.Issued,
            [new CreateInvoiceItemRequest("Line", "ks", 1, unitPrice, 23m)]);
    }
}
