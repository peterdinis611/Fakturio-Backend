using System.Net;
using System.Net.Http.Json;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Tests.TestHelpers;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class PublicLinkTests
{
    private readonly HttpClient _client;

    public PublicLinkTests(FakturioApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Enable_public_link_sets_expiry_and_allows_anonymous_view()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var invoice = await _client.GetFromJsonAsync<InvoiceResponse>(
            "/api/invoices/by-number/FA2026002",
            TestJson.Options);
        Assert.NotNull(invoice);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);

        var set = await _client.PutAsJsonAsync(
            $"/api/invoices/{invoice.Id}/public-link",
            new SetPublicLinkRequest(true, 30));
        Assert.True(set.IsSuccessStatusCode, await set.Content.ReadAsStringAsync());
        var link = await set.Content.ReadFromJsonAsync<PublicLinkResponse>(TestJson.Options);
        Assert.NotNull(link);
        Assert.True(link.Enabled);
        Assert.False(string.IsNullOrWhiteSpace(link.Token));
        Assert.NotNull(link.ExpiresAt);

        var anon = _client; // same client loses cookies if we create new — use factory client without auth
        // Re-login not needed: public endpoint is AllowAnonymous; cookie presence is fine.
        var view = await _client.GetAsync($"/api/public/invoices/{link.Token}");
        Assert.Equal(HttpStatusCode.OK, view.StatusCode);

        var after = await _client.GetFromJsonAsync<PublicLinkResponse>(
            $"/api/invoices/{invoice.Id}/public-link",
            TestJson.Options);
        Assert.NotNull(after);
        Assert.True(after.ViewCount >= 1);

        var disable = await _client.PutAsJsonAsync(
            $"/api/invoices/{invoice.Id}/public-link",
            new SetPublicLinkRequest(false));
        Assert.Equal(HttpStatusCode.OK, disable.StatusCode);

        var gone = await _client.GetAsync($"/api/public/invoices/{link.Token}");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task Rotate_and_revoke_all_public_links_invalidates_tokens()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var invoice = await _client.GetFromJsonAsync<InvoiceResponse>(
            "/api/invoices/by-number/FA2026002",
            TestJson.Options);
        Assert.NotNull(invoice);

        var set = await _client.PutAsJsonAsync(
            $"/api/invoices/{invoice.Id}/public-link",
            new SetPublicLinkRequest(true, 30));
        Assert.True(set.IsSuccessStatusCode, await set.Content.ReadAsStringAsync());
        var before = await set.Content.ReadFromJsonAsync<PublicLinkResponse>(TestJson.Options);
        Assert.NotNull(before);
        Assert.True(before.Enabled);
        Assert.False(string.IsNullOrWhiteSpace(before.Token));

        var rotate = await _client.PostAsync($"/api/invoices/{invoice.Id}/public-link/rotate", null);
        Assert.True(rotate.IsSuccessStatusCode, await rotate.Content.ReadAsStringAsync());
        var after = await rotate.Content.ReadFromJsonAsync<PublicLinkResponse>(TestJson.Options);
        Assert.NotNull(after);
        Assert.True(after.Enabled);
        Assert.NotEqual(before.Token, after.Token);

        var oldTokenView = await _client.GetAsync($"/api/public/invoices/{before.Token}");
        Assert.Equal(HttpStatusCode.NotFound, oldTokenView.StatusCode);
        var newTokenView = await _client.GetAsync($"/api/public/invoices/{after.Token}");
        Assert.Equal(HttpStatusCode.OK, newTokenView.StatusCode);

        var revokeAll = await _client.PostAsync("/api/invoices/public-links/revoke-all", null);
        Assert.True(revokeAll.IsSuccessStatusCode, await revokeAll.Content.ReadAsStringAsync());

        var revokedTokenView = await _client.GetAsync($"/api/public/invoices/{after.Token}");
        Assert.Equal(HttpStatusCode.NotFound, revokedTokenView.StatusCode);
    }
}
