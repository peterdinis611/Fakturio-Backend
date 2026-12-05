using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Fakturio.Api.Services.Banks;

/// <summary>
/// National bank directory (NBS SK + ČNB CZ) backed by the BankCodes table.
/// </summary>
public sealed class BankDirectoryService(
    AppDbContext db,
    HybridCache cache) : IBankDirectoryService
{
    private static readonly HybridCacheEntryOptions CacheOptions = new()
    {
        Expiration = TimeSpan.FromHours(12),
        LocalCacheExpiration = TimeSpan.FromHours(1),
    };

    public async Task<ServiceResult<BankCodeLookupResponse>> LookupAsync(
        string code,
        string? country = "SK",
        CancellationToken ct = default)
    {
        var cc = NormalizeCountry(country);
        var normalized = NormalizeCode(code);
        if (normalized is null)
        {
            return ServiceResult<BankCodeLookupResponse>.BadRequest(
                "Bank code must be 4 digits.",
                ErrorCodes.BadRequest);
        }

        var (found, name, bic) = await ResolveAsync(cc, normalized, ct);
        return ServiceResult<BankCodeLookupResponse>.Ok(new(
            normalized, cc, name, bic, found, SourceFor(cc)));
    }

    public async Task<ServiceResult<BankCodeListResponse>> ListAsync(
        string? country = "SK",
        CancellationToken ct = default)
    {
        var cc = NormalizeCountry(country);
        var items = await cache.GetOrCreateAsync(
            $"bank-codes:{cc}",
            async token =>
            {
                var rows = await db.BankCodes.AsNoTracking()
                    .Where(b => b.Country == cc)
                    .OrderBy(b => b.Code)
                    .Select(b => new BankCodeListItem(b.Code, b.Name, b.Bic))
                    .ToListAsync(token);
                return (IReadOnlyList<BankCodeListItem>)rows;
            },
            CacheOptions,
            tags: ["bank-codes"],
            cancellationToken: ct);

        return ServiceResult<BankCodeListResponse>.Ok(new(cc, items, SourceFor(cc)));
    }

    public async Task<(bool Found, string? Name, string? Bic)> ResolveAsync(
        string country,
        string bankCode,
        CancellationToken ct = default)
    {
        var cc = NormalizeCountry(country);
        var code = NormalizeCode(bankCode);
        if (code is null)
            return (false, null, null);

        var row = await cache.GetOrCreateAsync(
            $"bank-code:{cc}:{code}",
            async token => await db.BankCodes.AsNoTracking()
                .Where(b => b.Country == cc && b.Code == code)
                .Select(b => new { b.Name, b.Bic })
                .FirstOrDefaultAsync(token),
            CacheOptions,
            tags: ["bank-codes"],
            cancellationToken: ct);

        return row is null ? (false, null, null) : (true, row.Name, row.Bic);
    }

    private static string SourceFor(string country) =>
        country == "CZ" ? "cnb-db" : "nbs-db";

    private static string NormalizeCountry(string? country)
    {
        var cc = string.IsNullOrWhiteSpace(country)
            ? "SK"
            : country.Trim().ToUpperInvariant();
        return cc is "CZ" or "SK" ? cc : "SK";
    }

    private static string? NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var digits = new string(code.Where(char.IsDigit).ToArray());
        if (digits.Length is < 3 or > 4) return null;
        return digits.PadLeft(4, '0');
    }
}
