using System.Net;
using System.Net.Http.Json;
using Fakturio.Api.Dtos;
using Fakturio.Api.Tests.TestHelpers;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class BankDirectoryTests
{
    private readonly FakturioApiFactory _factory;

    public BankDirectoryTests(FakturioApiFactory factory) => _factory = factory;

    [Fact]
    public async Task List_sk_banks_from_database()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);

        var res = await client.GetAsync("/api/banks?country=SK");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<BankCodeListResponse>(TestJson.Options);
        Assert.NotNull(body);
        Assert.Equal("SK", body.Country);
        Assert.Equal("nbs-db", body.Source);
        Assert.NotEmpty(body.Items);
        Assert.Contains(body.Items, b => b.Code == "1100" && b.Name.Contains("Tatra", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Lookup_known_code_and_unknown_code()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);

        var hit = await client.GetFromJsonAsync<BankCodeLookupResponse>(
            "/api/banks/0900?country=SK",
            TestJson.Options);
        Assert.NotNull(hit);
        Assert.True(hit.Found);
        Assert.Equal("0900", hit.Code);
        Assert.False(string.IsNullOrWhiteSpace(hit.Name));

        var miss = await client.GetFromJsonAsync<BankCodeLookupResponse>(
            "/api/banks/9999?country=SK",
            TestJson.Options);
        Assert.NotNull(miss);
        Assert.False(miss.Found);
        Assert.Null(miss.Name);
    }

    [Fact]
    public async Task Legacy_integrations_routes_still_work()
    {
        var client = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(client);

        var list = await client.GetAsync("/api/integrations/bank-codes?country=CZ");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var body = await list.Content.ReadFromJsonAsync<BankCodeListResponse>(TestJson.Options);
        Assert.NotNull(body);
        Assert.Equal("CZ", body.Country);
        Assert.Equal("cnb-db", body.Source);
        Assert.NotEmpty(body.Items);
    }
}
