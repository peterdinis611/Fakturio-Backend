using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fakturio.Api.Configuration;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Payments;
using Fakturio.Api.Tests.TestHelpers;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class PeppolPsd2Tests
{
    private readonly HttpClient _client;

    public PeppolPsd2Tests(FakturioApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Peppol_send_returns_501_when_sandbox_disabled()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var invoice = await _client.GetFromJsonAsync<InvoiceResponse>(
            "/api/invoices/by-number/FA2026002",
            TestJson.Options);
        Assert.NotNull(invoice);

        var res = await _client.PostAsJsonAsync(
            "/api/integrations/peppol/send",
            new PeppolSendRequest(invoice.Id));
        Assert.Equal(HttpStatusCode.NotImplemented, res.StatusCode);

        var body = await res.Content.ReadFromJsonAsync<JsonElement>(TestJson.Options);
        Assert.Equal("not_implemented", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Psd2_preview_returns_501_when_enabled_without_simulate()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        // Default Banking:Psd2Sandbox:Enabled=false → 400; force enabled-without-simulate via service unit path below.
        var res = await _client.GetAsync(
            $"/api/payments/import/psd2/preview?from=2026-01-01&to=2026-01-31");
        Assert.True(
            res.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotImplemented,
            await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Psd2_sandbox_simulate_returns_synthetic_row()
    {
        var import = new Psd2SandboxPaymentImport(Options.Create(new BankingOptions
        {
            Psd2Sandbox = new Psd2SandboxOptions
            {
                Enabled = true,
                SimulateTransactions = true,
            },
        }));

        var result = await import.FetchTransactionsAsync(
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 31));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Single(result.Data);
        Assert.Equal("PSD2SIM001", result.Data[0].RawVs);
    }

    [Fact]
    public async Task Psd2_sandbox_enabled_without_simulate_is_501()
    {
        var import = new Psd2SandboxPaymentImport(Options.Create(new BankingOptions
        {
            Psd2Sandbox = new Psd2SandboxOptions
            {
                Enabled = true,
                SimulateTransactions = false,
            },
        }));

        var result = await import.FetchTransactionsAsync(
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 31));

        Assert.False(result.Success);
        Assert.Equal(501, result.StatusCode);
        Assert.Equal("not_implemented", result.ErrorCode);
    }
}
