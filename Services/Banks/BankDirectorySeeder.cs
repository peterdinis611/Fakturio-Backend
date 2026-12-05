using System.Text.Json;
using Fakturio.Api.Data;
using Fakturio.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Banks;

/// <summary>
/// Upserts SK/CZ bank codes from Data/bank-codes-*.json when the table is empty
/// or when a country is missing rows (idempotent by Country+Code).
/// </summary>
public static class BankDirectorySeeder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static async Task ApplyAsync(
        AppDbContext db,
        IHostEnvironment env,
        ILogger logger,
        CancellationToken ct = default)
    {
        if (!await HasBankCodesTableAsync(db, ct))
            return;

        await SeedCountryAsync(db, env, logger, "SK", "bank-codes-sk.json", ct);
        await SeedCountryAsync(db, env, logger, "CZ", "bank-codes-cz.json", ct);
    }

    private static async Task SeedCountryAsync(
        AppDbContext db,
        IHostEnvironment env,
        ILogger logger,
        string country,
        string fileName,
        CancellationToken ct)
    {
        var existing = await db.BankCodes.CountAsync(b => b.Country == country, ct);
        if (existing > 0)
            return;

        var path = Path.Combine(env.ContentRootPath, "Data", fileName);
        if (!File.Exists(path))
        {
            logger.LogWarning("Bank directory seed file missing: {Path}", path);
            return;
        }

        List<BankRow> rows;
        try
        {
            var json = await File.ReadAllTextAsync(path, ct);
            rows = JsonSerializer.Deserialize<List<BankRow>>(json, JsonOptions) ?? [];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read bank directory seed {File}", fileName);
            return;
        }

        var now = DateTime.UtcNow;
        var added = 0;
        foreach (var row in rows
                     .Where(r => !string.IsNullOrWhiteSpace(r.Code) && !string.IsNullOrWhiteSpace(r.Name))
                     .GroupBy(r => NormalizeCode(r.Code!), StringComparer.Ordinal)
                     .Where(g => g.Key is not null))
        {
            var first = row.First();
            db.BankCodes.Add(new BankCode
            {
                Country = country,
                Code = row.Key!,
                Name = first.Name!.Trim(),
                Bic = string.IsNullOrWhiteSpace(first.Bic)
                    ? null
                    : first.Bic!.Trim().ToUpperInvariant(),
                UpdatedAt = now,
            });
            added++;
        }

        if (added == 0)
            return;

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Count} {Country} bank codes from {File}.", added, country, fileName);
    }

    private static string? NormalizeCode(string code)
    {
        var digits = new string(code.Where(char.IsDigit).ToArray());
        if (digits.Length is < 3 or > 4) return null;
        return digits.PadLeft(4, '0');
    }

    private static async Task<bool> HasBankCodesTableAsync(AppDbContext db, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(ct);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = connection.GetType().Name.Contains("Npgsql", StringComparison.Ordinal)
            ? """SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'BankCodes';"""
            : """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'BankCodes';""";
        var count = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return count > 0;
    }

    private sealed class BankRow
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Bic { get; set; }
    }
}
