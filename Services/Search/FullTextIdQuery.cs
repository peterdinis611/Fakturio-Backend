using System.Data;
using System.Data.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Search;

/// <summary>Resolves entity IDs matching a full-text query for the active company.</summary>
public static class FullTextIdQuery
{
    public static async Task<IReadOnlyList<Guid>> CustomerIdsAsync(
        AppDbContext db,
        Guid companyId,
        string term,
        int limit,
        CancellationToken ct = default)
    {
        if (FullText.IsSqlite(db))
        {
            await SqliteFtsBootstrap.EnsureAsync(db, ct);
            var match = FullText.ToSqliteMatch(term);
            if (match is null) return [];
            var ids = await MatchSqliteAsync(db, "customers_fts", companyId, match, limit, ct);
            if (ids.Count > 0)
                return ids;

            // Fallback when FTS is stale (e.g. triggers missed a seed path).
            var like = "%" + LikeEscape.Escape(term) + "%";
            return await db.Customers.AsNoTracking()
                .Where(c => c.CompanyId == companyId)
                .Where(c =>
                    EF.Functions.Like(c.Name, like, "\\") ||
                    (c.Ico != null && EF.Functions.Like(c.Ico, like, "\\")) ||
                    (c.Email != null && EF.Functions.Like(c.Email, like, "\\")) ||
                    (c.City != null && EF.Functions.Like(c.City, like, "\\")) ||
                    (c.Dic != null && EF.Functions.Like(c.Dic, like, "\\")))
                .OrderBy(c => c.Name)
                .Take(limit)
                .Select(c => c.Id)
                .ToListAsync(ct);
        }

        var ts = FullText.ToPostgresTsQuery(term);
        if (ts is null) return [];

        return await db.Customers.AsNoTracking()
            .Where(c => c.CompanyId == companyId)
            .Where(c => EF.Functions.ToTsVector(
                    "simple",
                    c.Name + " " + (c.Ico ?? "") + " " + (c.Email ?? "") + " " + (c.City ?? "") + " " + (c.Dic ?? ""))
                .Matches(EF.Functions.ToTsQuery("simple", ts)))
            .OrderBy(c => c.Name)
            .Take(limit)
            .Select(c => c.Id)
            .ToListAsync(ct);
    }

    public static async Task<IReadOnlyList<Guid>> InvoiceIdsAsync(
        AppDbContext db,
        Guid companyId,
        string term,
        int limit,
        CancellationToken ct = default)
    {
        if (FullText.IsSqlite(db))
        {
            await SqliteFtsBootstrap.EnsureAsync(db, ct);
            var match = FullText.ToSqliteMatch(term);
            if (match is null) return [];
            var ids = await MatchSqliteAsync(db, "invoices_fts", companyId, match, limit, ct);
            if (ids.Count > 0)
                return ids;

            var like = "%" + LikeEscape.Escape(term) + "%";
            return await db.Invoices.AsNoTracking()
                .Where(i => i.CompanyId == companyId)
                .Where(i =>
                    EF.Functions.Like(i.Number, like, "\\") ||
                    EF.Functions.Like(i.CustomerName, like, "\\") ||
                    (i.VariableSymbol != null && EF.Functions.Like(i.VariableSymbol, like, "\\")) ||
                    (i.CustomerIco != null && EF.Functions.Like(i.CustomerIco, like, "\\")) ||
                    (i.Notes != null && EF.Functions.Like(i.Notes, like, "\\")) ||
                    (i.BankIban != null && EF.Functions.Like(i.BankIban, like, "\\")))
                .OrderByDescending(i => i.IssueDate)
                .Take(limit)
                .Select(i => i.Id)
                .ToListAsync(ct);
        }

        var ts = FullText.ToPostgresTsQuery(term);
        if (ts is null) return [];

        return await db.Invoices.AsNoTracking()
            .Where(i => i.CompanyId == companyId)
            .Where(i => EF.Functions.ToTsVector(
                    "simple",
                    i.Number + " " + i.CustomerName + " " + (i.VariableSymbol ?? "") + " "
                    + (i.CustomerIco ?? "") + " " + (i.Notes ?? "") + " " + (i.BankIban ?? ""))
                .Matches(EF.Functions.ToTsQuery("simple", ts)))
            .OrderByDescending(i => i.IssueDate)
            .Take(limit)
            .Select(i => i.Id)
            .ToListAsync(ct);
    }

    public static async Task<IReadOnlyList<Guid>> NoteIdsAsync(
        AppDbContext db,
        Guid companyId,
        string term,
        int limit,
        CancellationToken ct = default)
    {
        if (FullText.IsSqlite(db))
        {
            await SqliteFtsBootstrap.EnsureAsync(db, ct);
            var match = FullText.ToSqliteMatch(term);
            if (match is null) return [];
            var ids = await MatchSqliteAsync(db, "notes_fts", companyId, match, limit, ct);
            if (ids.Count > 0)
                return ids;

            var like = "%" + LikeEscape.Escape(term) + "%";
            return await db.Notes.AsNoTracking()
                .Where(n => n.CompanyId == companyId)
                .Where(n =>
                    EF.Functions.Like(n.Title, like, "\\") ||
                    EF.Functions.Like(n.Body, like, "\\"))
                .OrderByDescending(n => n.UpdatedAt)
                .Take(limit)
                .Select(n => n.Id)
                .ToListAsync(ct);
        }

        var ts = FullText.ToPostgresTsQuery(term);
        if (ts is null) return [];

        return await db.Notes.AsNoTracking()
            .Where(n => n.CompanyId == companyId)
            .Where(n => EF.Functions.ToTsVector("simple", n.Title + " " + n.Body)
                .Matches(EF.Functions.ToTsQuery("simple", ts)))
            .OrderByDescending(n => n.UpdatedAt)
            .Take(limit)
            .Select(n => n.Id)
            .ToListAsync(ct);
    }

    public static async Task<IReadOnlyList<Guid>> ServiceIdsAsync(
        AppDbContext db,
        Guid companyId,
        string term,
        int limit,
        CancellationToken ct = default)
    {
        if (FullText.IsSqlite(db))
        {
            await SqliteFtsBootstrap.EnsureAsync(db, ct);
            var match = FullText.ToSqliteMatch(term);
            if (match is null) return [];
            var ids = await MatchSqliteAsync(db, "services_fts", companyId, match, limit, ct);
            if (ids.Count > 0)
                return ids;

            var like = "%" + LikeEscape.Escape(term) + "%";
            return await db.ServiceCatalogItems.AsNoTracking()
                .Where(s => s.CompanyId == companyId)
                .Where(s => EF.Functions.Like(s.Description, like, "\\"))
                .OrderBy(s => s.SortOrder)
                .Take(limit)
                .Select(s => s.Id)
                .ToListAsync(ct);
        }

        var ts = FullText.ToPostgresTsQuery(term);
        if (ts is null) return [];

        return await db.ServiceCatalogItems.AsNoTracking()
            .Where(s => s.CompanyId == companyId)
            .Where(s => EF.Functions.ToTsVector("simple", s.Description)
                .Matches(EF.Functions.ToTsQuery("simple", ts)))
            .OrderBy(s => s.SortOrder)
            .Take(limit)
            .Select(s => s.Id)
            .ToListAsync(ct);
    }

    private static async Task<IReadOnlyList<Guid>> MatchSqliteAsync(
        AppDbContext db,
        string ftsTable,
        Guid companyId,
        string match,
        int limit,
        CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(ct);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"""
            SELECT f.id FROM {ftsTable} AS f
            WHERE {ftsTable} MATCH $match
              AND lower(f.company_id) = lower($companyId)
            LIMIT $limit;
            """;

        AddParam(cmd, "$match", match);
        AddParam(cmd, "$companyId", companyId.ToString());
        AddParam(cmd, "$limit", limit);

        var ids = new List<Guid>();
        try
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (Guid.TryParse(reader.GetString(0), out var id))
                    ids.Add(id);
            }
        }
        catch (DbException)
        {
            // FTS missing / corrupt — caller falls back to LIKE.
            return [];
        }

        return ids;
    }

    private static void AddParam(DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }
}
