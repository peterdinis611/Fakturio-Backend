using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fakturio.Api.Common;
using Fakturio.Api.Configuration;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Services.Common;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Expenses;

/// <summary>
/// Expense receipt OCR: optional vision API, otherwise heuristic parse of embedded text (PDF/plain).
/// Creates structured suggestions — does not auto-create documents.
/// </summary>
public sealed partial class HeuristicExpenseOcrService(
    IHttpClientFactory httpClientFactory,
    IOptions<OcrOptions> options) : IExpenseOcrService
{
    public async Task<ServiceResult<ExpenseOcrResponse>> ParseAsync(
        Stream file,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        var opts = options.Value;
        if (!opts.Enabled)
        {
            return ServiceResult<ExpenseOcrResponse>.Fail(
                "Expense OCR is not enabled. Set Ocr:Enabled=true.",
                StatusCodes.Status501NotImplemented,
                ErrorCodes.NotImplemented);
        }

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        if (bytes.Length == 0)
            return ServiceResult<ExpenseOcrResponse>.BadRequest("Empty file.", ErrorCodes.BadRequest);
        if (bytes.Length > 8 * 1024 * 1024)
            return ServiceResult<ExpenseOcrResponse>.BadRequest("File too large (max 8 MB).", ErrorCodes.BadRequest);

        if (!string.IsNullOrWhiteSpace(opts.VisionApiBaseUrl) && !string.IsNullOrWhiteSpace(opts.VisionApiKey))
        {
            var vision = await TryVisionAsync(bytes, fileName, contentType, opts, ct);
            if (vision is not null)
                return ServiceResult<ExpenseOcrResponse>.Ok(vision);
        }

        var text = ExtractText(bytes, contentType, fileName);
        if (string.IsNullOrWhiteSpace(text))
        {
            return ServiceResult<ExpenseOcrResponse>.Ok(new ExpenseOcrResponse(
                null, null, null, null, null, null, null,
                "EUR", null, null, null,
                [],
                "heuristic",
                null));
        }

        return ServiceResult<ExpenseOcrResponse>.Ok(ParseHeuristic(text));
    }

    private async Task<ExpenseOcrResponse?> TryVisionAsync(
        byte[] bytes,
        string fileName,
        string contentType,
        OcrOptions opts,
        CancellationToken ct)
    {
        try
        {
            var client = httpClientFactory.CreateClient("expense-ocr");
            var b64 = Convert.ToBase64String(bytes);
            var mime = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
            var payload = new
            {
                model = opts.VisionModel,
                messages = new object[]
                {
                    new
                    {
                        role = "user",
                        content = new object[]
                        {
                            new
                            {
                                type = "text",
                                text = """
                                    Extract Slovak/Czech receipt or invoice fields as JSON only:
                                    supplierName, supplierIco, supplierDic, supplierIcDph, invoiceNumber,
                                    issueDate (yyyy-MM-dd), dueDate, currency, subtotal, vatTotal, total,
                                    lines:[{description,quantity,unitPrice,vatRate}].
                                    Numbers as decimals. Missing fields null.
                                    """
                            },
                            new
                            {
                                type = "image_url",
                                image_url = new { url = $"data:{mime};base64,{b64}" }
                            }
                        }
                    }
                },
                response_format = new { type = "json_object" }
            };

            using var response = await client.PostAsJsonAsync("chat/completions", payload, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();
            if (string.IsNullOrWhiteSpace(content))
                return null;

            return ParseVisionJson(content);
        }
        catch
        {
            return null;
        }
    }

    private static ExpenseOcrResponse ParseVisionJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var lines = new List<ExpenseOcrLineSuggestion>();
        if (root.TryGetProperty("lines", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var line in arr.EnumerateArray())
            {
                lines.Add(new ExpenseOcrLineSuggestion(
                    ReadStr(line, "description") ?? "Položka",
                    ReadDec(line, "quantity") ?? 1m,
                    ReadDec(line, "unitPrice") ?? 0m,
                    ReadDec(line, "vatRate") ?? 23m));
            }
        }

        return new ExpenseOcrResponse(
            ReadStr(root, "supplierName"),
            ReadStr(root, "supplierIco"),
            ReadStr(root, "supplierDic"),
            ReadStr(root, "supplierIcDph"),
            ReadStr(root, "invoiceNumber"),
            ReadDate(root, "issueDate"),
            ReadDate(root, "dueDate"),
            ReadStr(root, "currency") ?? "EUR",
            ReadDec(root, "subtotal"),
            ReadDec(root, "vatTotal"),
            ReadDec(root, "total"),
            lines,
            "vision",
            null);
    }

    public static ExpenseOcrResponse ParseHeuristic(string text)
    {
        var ico = IcoRegex().Match(text).Groups["n"].Value;
        if (string.IsNullOrEmpty(ico))
            ico = null;
        var dic = DicRegex().Match(text).Groups["n"].Value;
        if (string.IsNullOrEmpty(dic))
            dic = null;
        var icDph = IcDphRegex().Match(text).Groups["n"].Value;
        if (string.IsNullOrEmpty(icDph))
            icDph = null;

        var totals = AmountRegex().Matches(text)
            .Select(m => decimal.TryParse(m.Groups["a"].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : (decimal?)null)
            .Where(d => d is > 0)
            .Select(d => d!.Value)
            .Distinct()
            .OrderByDescending(d => d)
            .ToList();

        var total = totals.FirstOrDefault();
        DateOnly? issue = null;
        var dateMatch = DateRegex().Match(text);
        if (dateMatch.Success
            && DateOnly.TryParseExact(
                dateMatch.Value,
                ["dd.MM.yyyy", "dd.MM.yy", "yyyy-MM-dd"],
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            issue = parsed;
        }

        var lines = new List<ExpenseOcrLineSuggestion>();
        if (total > 0)
        {
            lines.Add(new ExpenseOcrLineSuggestion(
                "Položka z dokladu (OCR)",
                1m,
                Math.Round(total / 1.23m, 2, MidpointRounding.AwayFromZero),
                23m));
        }

        var excerpt = text.Length <= 400 ? text : text[..400];
        return new ExpenseOcrResponse(
            null,
            ico,
            dic,
            icDph,
            null,
            issue,
            null,
            "EUR",
            lines.Count > 0 ? lines[0].UnitPrice : null,
            lines.Count > 0 ? Math.Round(lines[0].UnitPrice * 0.23m, 2) : null,
            total > 0 ? total : null,
            lines,
            "heuristic",
            excerpt);
    }

    private static string ExtractText(byte[] bytes, string contentType, string fileName)
    {
        var name = fileName.ToLowerInvariant();
        if (contentType.Contains("text", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".txt", StringComparison.Ordinal)
            || name.EndsWith(".csv", StringComparison.Ordinal))
        {
            return Encoding.UTF8.GetString(bytes);
        }

        // Best-effort: pull printable ASCII/UTF-8 runs from PDF binaries.
        var sb = new StringBuilder();
        var run = new StringBuilder();
        foreach (var b in bytes)
        {
            if (b is >= 32 and <= 126 or 10 or 13)
            {
                run.Append((char)b);
            }
            else
            {
                if (run.Length >= 4)
                    sb.AppendLine(run.ToString());
                run.Clear();
            }
        }

        if (run.Length >= 4)
            sb.AppendLine(run.ToString());
        return sb.ToString();
    }

    private static string? ReadStr(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static decimal? ReadDec(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var p))
            return null;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetDecimal(out var d))
            return d;
        if (p.ValueKind == JsonValueKind.String
            && decimal.TryParse(p.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var s))
            return s;
        return null;
    }

    private static DateOnly? ReadDate(JsonElement el, string name)
    {
        var s = ReadStr(el, name);
        if (string.IsNullOrWhiteSpace(s))
            return null;
        return DateOnly.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    [GeneratedRegex(@"IČO[:\s]*?(?<n>\d{6,10})", RegexOptions.IgnoreCase)]
    private static partial Regex IcoRegex();

    [GeneratedRegex(@"DIČ[:\s]*?(?<n>\d{10})", RegexOptions.IgnoreCase)]
    private static partial Regex DicRegex();

    [GeneratedRegex(@"IČ\s*DPH[:\s]*?(?<n>SK\d{10})", RegexOptions.IgnoreCase)]
    private static partial Regex IcDphRegex();

    [GeneratedRegex(@"(?<a>\d+[.,]\d{2})\s*(?:€|EUR)?", RegexOptions.IgnoreCase)]
    private static partial Regex AmountRegex();

    [GeneratedRegex(@"\b\d{1,2}\.\d{1,2}\.\d{2,4}\b|\b\d{4}-\d{2}-\d{2}\b")]
    private static partial Regex DateRegex();
}
