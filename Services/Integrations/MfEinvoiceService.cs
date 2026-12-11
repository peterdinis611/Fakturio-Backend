using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Fakturio.Api.Common;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Security;
using Fakturio.Api.Validation;

namespace Fakturio.Api.Services.Integrations;

/// <summary>
/// MF SR eInvoice — public metadata lookup + authenticated Súkromná zóna (API-Key JWT).
/// </summary>
public sealed class MfEinvoiceService(
    IHttpClientFactory httpClientFactory,
    IIntegrationSecretProtector secrets,
    ILogger<MfEinvoiceService> logger) : IMfEinvoiceService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public async Task<ServiceResult<MfEinvoiceLookupResponse>> SearchByIcoAsync(
        string ico,
        CancellationToken ct = default)
    {
        var normalized = SlovakValidators.NormalizeIco(ico);
        if (normalized is null || !SlovakValidators.BeValidIco(normalized))
        {
            return ServiceResult<MfEinvoiceLookupResponse>.BadRequest(
                "IČO must be 8 digits with a valid checksum.",
                ErrorCodes.InvalidIco);
        }

        foreach (var clientName in new[] { "mfeinvoice", "mfeinvoice-dev" })
        {
            try
            {
                var client = httpClientFactory.CreateClient(clientName);
                using var response = await client.GetAsync(
                    $"invoices?limit=10&CustomerIco={Uri.EscapeDataString(normalized)}",
                    ct);

                if (!response.IsSuccessStatusCode)
                {
                    using var response2 = await client.GetAsync(
                        $"invoices?limit=10&SupplierIco={Uri.EscapeDataString(normalized)}",
                        ct);
                    if (!response2.IsSuccessStatusCode)
                    {
                        logger.LogDebug(
                            "MF eInvoice {Client} HTTP {Status}",
                            clientName,
                            (int)response2.StatusCode);
                        continue;
                    }

                    return await ParseLookupAsync(normalized, response2, clientName, ct);
                }

                return await ParseLookupAsync(normalized, response, clientName, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "MF eInvoice {Client} failed for {Ico}", clientName, normalized);
            }
        }

        return SoftLookup(normalized);
    }

    public async Task<ServiceResult<MfSubmitResult>> SubmitXmlAsync(
        CompanySettings company,
        string ublXml,
        bool test,
        CancellationToken ct = default)
    {
        var auth = TryBuildAuth(company);
        if (auth is null)
        {
            return ServiceResult<MfSubmitResult>.Fail(
                "MF e-faktúra nie je nakonfigurovaná. Nastav User ID a RSA private key v nastaveniach firmy.",
                StatusCodes.Status400BadRequest,
                ErrorCodes.BadRequest);
        }

        var client = httpClientFactory.CreateClient(auth.Value.ClientName);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            test ? "invoices/test" : "invoices");
        request.Headers.TryAddWithoutValidation("X-API-Key", auth.Value.ApiKey);
        request.Content = new StringContent(ublXml, Encoding.UTF8, "application/xml");

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return ServiceResult<MfSubmitResult>.Fail(
                $"MF eInvoice API unreachable: {ex.Message}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "MF submit failed HTTP {Status}: {Body}",
                (int)response.StatusCode,
                Truncate(body));
            return ServiceResult<MfSubmitResult>.Fail(
                $"MF eInvoice returned {(int)response.StatusCode}: {Truncate(body, 240)}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        string? externalId = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("id", out var idProp))
                externalId = idProp.GetString() ?? idProp.ToString();
        }
        catch (JsonException)
        {
            // ignore — some responses may be empty
        }

        return ServiceResult<MfSubmitResult>.Ok(
            new MfSubmitResult(externalId, Truncate(body, 4000), (int)response.StatusCode),
            StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<MfEinvoiceInboxResponse>> ListUserInvoicesAsync(
        CompanySettings company,
        CancellationToken ct = default)
    {
        var auth = TryBuildAuth(company);
        if (auth is null)
        {
            return ServiceResult<MfEinvoiceInboxResponse>.Fail(
                "MF e-faktúra nie je nakonfigurovaná.",
                StatusCodes.Status400BadRequest,
                ErrorCodes.BadRequest);
        }

        var client = httpClientFactory.CreateClient(auth.Value.ClientName);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"users/{auth.Value.UserId}/invoices?limit=50&order=desc");
        request.Headers.TryAddWithoutValidation("X-API-Key", auth.Value.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return ServiceResult<MfEinvoiceInboxResponse>.Fail(
                $"MF eInvoice API unreachable: {ex.Message}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            return ServiceResult<MfEinvoiceInboxResponse>.Fail(
                $"MF inbox HTTP {(int)response.StatusCode}: {Truncate(err, 200)}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var items = ExtractInbox(json).Take(50).ToList();
        var source = company.MfEinvoiceUseDev ? "mfsr-einvoice-dev" : "mfsr-einvoice";
        return ServiceResult<MfEinvoiceInboxResponse>.Ok(new(items, source));
    }

    public async Task<ServiceResult<MfInvoiceMeta?>> GetInvoiceMetaAsync(
        CompanySettings company,
        string externalId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(externalId))
        {
            return ServiceResult<MfInvoiceMeta?>.BadRequest(
                "ExternalId is required.",
                ErrorCodes.BadRequest);
        }

        var auth = TryBuildAuth(company);
        if (auth is null)
        {
            return ServiceResult<MfInvoiceMeta?>.Fail(
                "MF e-faktúra nie je nakonfigurovaná.",
                StatusCodes.Status400BadRequest,
                ErrorCodes.BadRequest);
        }

        var client = httpClientFactory.CreateClient(auth.Value.ClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"invoices/{externalId.Trim()}");
        request.Headers.TryAddWithoutValidation("X-API-Key", auth.Value.ApiKey);

        try
        {
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return ServiceResult<MfInvoiceMeta?>.Ok(null);

            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct);
                return ServiceResult<MfInvoiceMeta?>.Fail(
                    $"MF status HTTP {(int)response.StatusCode}: {Truncate(err, 200)}",
                    StatusCodes.Status502BadGateway,
                    ErrorCodes.BadRequest);
            }

            var json = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
            return ServiceResult<MfInvoiceMeta?>.Ok(ParseMeta(json));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return ServiceResult<MfInvoiceMeta?>.Fail(
                $"MF eInvoice API unreachable: {ex.Message}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }
    }

    private (string ClientName, string ApiKey, int UserId)? TryBuildAuth(CompanySettings company)
    {
        if (company.MfEinvoiceUserId is null or <= 0)
            return null;

        var pem = secrets.Unprotect(company.MfEinvoicePrivateKeyPem);
        if (string.IsNullOrWhiteSpace(pem))
            return null;

        try
        {
            var jwt = MfEinvoiceAuth.CreateApiKeyJwt(company.MfEinvoiceUserId.Value, pem);
            var clientName = company.MfEinvoiceUseDev ? "mfeinvoice-dev" : "mfeinvoice";
            return (clientName, jwt, company.MfEinvoiceUserId.Value);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to build MF API key JWT");
            return null;
        }
    }

    private static async Task<ServiceResult<MfEinvoiceLookupResponse>> ParseLookupAsync(
        string ico,
        HttpResponseMessage response,
        string clientName,
        CancellationToken ct)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var items = ExtractLookup(json).Take(10).ToList();
        var source = clientName.Contains("dev", StringComparison.Ordinal)
            ? "mfsr-einvoice-dev"
            : "mfsr-einvoice";
        return ServiceResult<MfEinvoiceLookupResponse>.Ok(new(
            ico, items.Count > 0, items, items.Count > 0 ? source : $"{source}-empty"));
    }

    private static ServiceResult<MfEinvoiceLookupResponse> SoftLookup(string ico) =>
        ServiceResult<MfEinvoiceLookupResponse>.Ok(new(
            ico, false, [], "mfsr-einvoice-soft-fail"));

    private static IEnumerable<MfEinvoiceItem> ExtractLookup(JsonElement root)
    {
        foreach (var el in EnumerateInvoiceArray(root))
        {
            yield return new MfEinvoiceItem(
                Str(el, "id"),
                Str(el, "format"),
                Str(el, "customerName") ?? Str(el, "customer_name"),
                Str(el, "supplierName") ?? Str(el, "supplier_name"),
                Str(el, "customerIco") ?? Str(el, "customer_ico"),
                Str(el, "supplierIco") ?? Str(el, "supplier_ico"),
                Str(el, "issueDate") ?? Str(el, "issuedAt") ?? Str(el, "uploadTime"));
        }
    }

    private static IEnumerable<MfEinvoiceInboxItem> ExtractInbox(JsonElement root)
    {
        foreach (var el in EnumerateInvoiceArray(root))
        {
            yield return new MfEinvoiceInboxItem(
                Str(el, "id"),
                Str(el, "format"),
                Str(el, "customerName"),
                Str(el, "supplierName"),
                Str(el, "customerIco"),
                Str(el, "supplierIco"),
                Str(el, "issueDate"),
                Bool(el, "test"));
        }
    }

    private static MfInvoiceMeta ParseMeta(JsonElement el) => new(
        Str(el, "id"),
        Str(el, "format"),
        Str(el, "customerIco"),
        Str(el, "supplierIco"),
        Str(el, "issueDate"),
        Bool(el, "test"));

    private static IEnumerable<JsonElement> EnumerateInvoiceArray(JsonElement root)
    {
        JsonElement array = default;
        if (root.ValueKind == JsonValueKind.Array) array = root;
        else if (root.TryGetProperty("invoices", out var inv)) array = inv;
        else if (root.TryGetProperty("data", out var data)) array = data;
        else yield break;

        if (array.ValueKind != JsonValueKind.Array) yield break;
        foreach (var el in array.EnumerateArray())
        {
            if (el.ValueKind == JsonValueKind.Object)
                yield return el;
        }
    }

    private static string? Str(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : p.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False
                ? p.ToString()
                : null;

    private static bool Bool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p)
        && (p.ValueKind == JsonValueKind.True
            || (p.ValueKind == JsonValueKind.String
                && bool.TryParse(p.GetString(), out var b)
                && b));

    private static string Truncate(string value, int max = 500) =>
        value.Length <= max ? value : value[..max];
}
