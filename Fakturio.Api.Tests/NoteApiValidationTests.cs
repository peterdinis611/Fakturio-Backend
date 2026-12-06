using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fakturio.Api.Tests.TestHelpers;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class NoteApiValidationTests
{
    private readonly HttpClient _client;

    public NoteApiValidationTests(FakturioApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Create_note_with_blank_title_returns_unified_validation_envelope()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/notes",
            new { title = "   ", body = "x", bodyFormat = "html", isPinned = false });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        var root = doc.RootElement;

        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.Equal("validation_failed", root.GetProperty("code").GetString());
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(
            errors.TryGetProperty("Title", out var titleErrors)
            || errors.TryGetProperty("title", out titleErrors));
        Assert.True(titleErrors.GetArrayLength() > 0);
        Assert.Contains("povinný", titleErrors[0].GetString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_note_with_unknown_format_returns_field_error()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/notes",
            new { title = "Ok", body = "x", bodyFormat = "rtf", isPinned = false });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        var errors = doc.RootElement.GetProperty("errors");
        Assert.True(
            errors.TryGetProperty("BodyFormat", out _)
            || errors.TryGetProperty("bodyFormat", out _));
    }

    [Fact]
    public async Task Public_link_expires_out_of_range_returns_400()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var invoice = await _client.GetFromJsonAsync<JsonElement>(
            "/api/invoices/by-number/FA2026002",
            TestJson.Options);
        var id = invoice.GetProperty("id").GetGuid();

        var response = await _client.PutAsJsonAsync(
            $"/api/invoices/{id}/public-link",
            new { enabled = true, expiresInDays = 999 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        Assert.Equal("validation_failed", doc.RootElement.GetProperty("code").GetString());
    }
}
