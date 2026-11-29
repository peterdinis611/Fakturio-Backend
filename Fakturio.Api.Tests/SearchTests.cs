using System.Net;
using System.Net.Http.Json;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Tests.TestHelpers;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class SearchTests
{
    private readonly HttpClient _client;

    public SearchTests(FakturioApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Global_search_finds_demo_customer_by_name_prefix()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var res = await _client.GetAsync("/api/search?q=Ateli&types=Customers");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var body = await res.Content.ReadFromJsonAsync<GlobalSearchResponse>(TestJson.Options);
        Assert.NotNull(body);
        Assert.Contains(body.Hits, h =>
            h.Type == "customer"
            && h.Title.Contains("Ateli", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Global_search_finds_invoice_by_number()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var res = await _client.GetAsync("/api/search?q=FA2026002&types=Invoices");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var body = await res.Content.ReadFromJsonAsync<GlobalSearchResponse>(TestJson.Options);
        Assert.NotNull(body);
        Assert.Contains(body.Hits, h => h.Type == "invoice" && h.Title == "FA2026002");
    }

    [Fact]
    public async Task Search_rejects_empty_query()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var res = await _client.GetAsync("/api/search?q=");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Customer_list_search_uses_fts()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var res = await _client.GetFromJsonAsync<PagedResponse<CustomerResponse>>(
            "/api/customers?search=Kavia&pageSize=10",
            TestJson.Options);
        Assert.NotNull(res);
        Assert.NotEmpty(res.Items);
        Assert.Contains(res.Items, c => c.Name.Contains("Kavia", StringComparison.OrdinalIgnoreCase));
    }
}
