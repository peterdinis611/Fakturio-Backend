using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Fakturio.Api.Common;
using Fakturio.Api.Configuration;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Services.Common;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Payments;

/// <summary>
/// PSD2 AIS HTTP connector. Expects JSON with a transactions.booked (or transactions / data) array
/// of objects containing amount, bookingDate/valueDate, remittanceInformationUnstructured / endToEndId.
/// </summary>
public sealed class Psd2AisPaymentImport(
    IHttpClientFactory httpClientFactory,
    IOptions<BankingOptions> options) : IBankPaymentImport
{
    public string ProviderKey => "psd2-ais";

    public async Task<ServiceResult<IReadOnlyList<PaymentImportSourceRow>>> FetchTransactionsAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        var opts = options.Value.Psd2Ais;
        if (!opts.Enabled || string.IsNullOrWhiteSpace(opts.BaseUrl))
        {
            return ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.BadRequest(
                "PSD2 AIS is not configured. Set Banking:Psd2Ais:Enabled and BaseUrl, or use FIO/CSV/sandbox.",
                ErrorCodes.BadRequest);
        }

        if (string.IsNullOrWhiteSpace(opts.AccountId))
        {
            return ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.BadRequest(
                "Banking:Psd2Ais:AccountId is required.",
                ErrorCodes.BadRequest);
        }

        if (to < from)
        {
            return ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.BadRequest(
                "Invalid date range.",
                ErrorCodes.BadRequest);
        }

        var path = (opts.TransactionsPath ?? "")
            .Replace("{accountId}", Uri.EscapeDataString(opts.AccountId.Trim()), StringComparison.Ordinal)
            .Replace("{from}", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{to}", to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .TrimStart('/');

        var client = httpClientFactory.CreateClient("psd2-ais");
        HttpResponseMessage response;
        try
        {
            response = await client.GetAsync(path, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.Fail(
                $"PSD2 AIS unreachable: {ex.Message}",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        if (!response.IsSuccessStatusCode)
        {
            return ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.Fail(
                $"PSD2 AIS returned {(int)response.StatusCode}.",
                StatusCodes.Status502BadGateway,
                ErrorCodes.BadRequest);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var rows = ParseTransactions(doc.RootElement);
        return ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.Ok(rows);
    }

    public static IReadOnlyList<PaymentImportSourceRow> ParseTransactions(JsonElement root)
    {
        var booked = FindBookedArray(root);
        if (booked is null)
            return [];

        var list = new List<PaymentImportSourceRow>();
        var index = 1;
        foreach (var tx in booked.Value.EnumerateArray())
        {
            var amount = ReadAmount(tx);
            if (amount is null or <= 0)
                continue; // credits only for receivable matching

            var date = ReadString(tx, "bookingDate")
                ?? ReadString(tx, "valueDate")
                ?? ReadString(tx, "date")
                ?? "";
            var vs = ReadString(tx, "endToEndId")
                ?? ReadString(tx, "transactionId")
                ?? ExtractVs(ReadString(tx, "remittanceInformationUnstructured"))
                ?? "";
            var party = ReadString(tx, "debtorName")
                ?? ReadNested(tx, "debtorAccount", "iban")
                ?? "";
            var note = ReadString(tx, "remittanceInformationUnstructured")
                ?? ReadString(tx, "additionalInformation")
                ?? "";
            var currency = ReadCurrency(tx) ?? "EUR";

            list.Add(new PaymentImportSourceRow(
                index++,
                vs,
                amount.Value,
                date,
                party,
                note,
                currency));
        }

        return list;
    }

    private static JsonElement? FindBookedArray(JsonElement root)
    {
        if (root.TryGetProperty("transactions", out var tx))
        {
            if (tx.TryGetProperty("booked", out var booked) && booked.ValueKind == JsonValueKind.Array)
                return booked;
            if (tx.ValueKind == JsonValueKind.Array)
                return tx;
        }

        if (root.TryGetProperty("booked", out var b) && b.ValueKind == JsonValueKind.Array)
            return b;
        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            return data;
        if (root.ValueKind == JsonValueKind.Array)
            return root;
        return null;
    }

    private static decimal? ReadAmount(JsonElement tx)
    {
        if (tx.TryGetProperty("transactionAmount", out var ta))
        {
            if (ta.TryGetProperty("amount", out var a))
                return ParseDecimal(a);
        }

        if (tx.TryGetProperty("amount", out var amount))
        {
            if (amount.ValueKind == JsonValueKind.Object && amount.TryGetProperty("amount", out var nested))
                return ParseDecimal(nested);
            return ParseDecimal(amount);
        }

        return null;
    }

    private static string? ReadCurrency(JsonElement tx)
    {
        if (tx.TryGetProperty("transactionAmount", out var ta)
            && ta.TryGetProperty("currency", out var c)
            && c.ValueKind == JsonValueKind.String)
            return c.GetString();
        if (tx.TryGetProperty("currency", out var cur) && cur.ValueKind == JsonValueKind.String)
            return cur.GetString();
        return null;
    }

    private static decimal? ParseDecimal(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Number => el.TryGetDecimal(out var d) ? d : null,
        JsonValueKind.String when decimal.TryParse(
            el.GetString(),
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var parsed) => parsed,
        _ => null,
    };

    private static string? ReadString(JsonElement tx, string name) =>
        tx.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;

    private static string? ReadNested(JsonElement tx, string parent, string child)
    {
        if (!tx.TryGetProperty(parent, out var p) || p.ValueKind != JsonValueKind.Object)
            return null;
        return ReadString(p, child);
    }

    private static string? ExtractVs(string? remittance)
    {
        if (string.IsNullOrWhiteSpace(remittance))
            return null;
        var digits = new string(remittance.Where(char.IsDigit).ToArray());
        return digits.Length >= 4 ? digits : remittance.Trim();
    }
}
