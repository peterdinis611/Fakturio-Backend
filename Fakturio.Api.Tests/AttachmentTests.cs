using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Tests.TestHelpers;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class AttachmentTests
{
    private readonly HttpClient _client;

    public AttachmentTests(FakturioApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Upload_list_download_delete_attachment()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var invoice = await _client.GetFromJsonAsync<InvoiceResponse>(
            "/api/invoices/by-number/FA2026001",
            TestJson.Options);
        Assert.NotNull(invoice);

        // Minimal PDF header — content-type pdf is allowed.
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pdfBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileContent, "file", "receipt.pdf");

        var upload = await _client.PostAsync($"/api/invoices/{invoice.Id}/attachments", form);
        Assert.True(upload.IsSuccessStatusCode, await upload.Content.ReadAsStringAsync());
        var created = await upload.Content.ReadFromJsonAsync<InvoiceAttachmentResponse>(TestJson.Options);
        Assert.NotNull(created);
        Assert.Equal("receipt.pdf", created.FileName);
        Assert.Equal("application/pdf", created.ContentType);

        var list = await _client.GetFromJsonAsync<List<InvoiceAttachmentResponse>>(
            $"/api/invoices/{invoice.Id}/attachments",
            TestJson.Options);
        Assert.NotNull(list);
        Assert.Contains(list, a => a.Id == created.Id);

        var download = await _client.GetAsync($"/api/attachments/{created.Id}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        var bytes = await download.Content.ReadAsByteArrayAsync();
        Assert.Equal(pdfBytes.Length, bytes.Length);

        var del = await _client.DeleteAsync($"/api/attachments/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);

        var missing = await _client.GetAsync($"/api/attachments/{created.Id}/download");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Upload_rejects_disallowed_content_type()
    {
        await DemoAuth.LoginAsDemoAsync(_client);

        var invoice = await _client.GetFromJsonAsync<InvoiceResponse>(
            "/api/invoices/by-number/FA2026001",
            TestJson.Options);
        Assert.NotNull(invoice);

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent("not-an-image"u8.ToArray());
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(fileContent, "file", "notes.txt");

        var upload = await _client.PostAsync($"/api/invoices/{invoice.Id}/attachments", form);
        Assert.Equal(HttpStatusCode.BadRequest, upload.StatusCode);
    }
}
