using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Search;

/// <summary>
/// Provider-aware full-text helpers: SQLite FTS5 MATCH / Postgres tsvector.
/// </summary>
public static partial class FullText
{
    private static readonly Regex TokenSplit = TokenSplitRegex();
    private static readonly Regex UnsafeTokenChars = UnsafeTokenCharsRegex();

    public static bool IsPostgres(DbContext db) =>
        db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsSqlite(DbContext db) =>
        db.Database.IsSqlite();

    /// <summary>FTS5 MATCH expression (AND of prefix tokens).</summary>
    public static string? ToSqliteMatch(string term)
    {
        var tokens = Tokenize(term);
        if (tokens.Count == 0)
            return null;

        // Unquoted prefix tokens — FTS5 `"token"*` is less reliable across builds.
        return string.Join(" AND ", tokens.Select(SanitizeFtsToken));
    }

    private static string SanitizeFtsToken(string token)
    {
        var cleaned = new string(token.Where(c =>
            char.IsLetterOrDigit(c) || c is '_' or '-' or '@' or '.').ToArray());
        return cleaned.Length == 0 ? "x*" : $"{cleaned}*";
    }

    /// <summary>Postgres tsquery with prefix matching (simple config).</summary>
    public static string? ToPostgresTsQuery(string term)
    {
        var tokens = Tokenize(term);
        if (tokens.Count == 0)
            return null;

        return string.Join(" & ", tokens.Select(t => $"{EscapeTsToken(t)}:*"));
    }

    public static IReadOnlyList<string> Tokenize(string term)
    {
        if (string.IsNullOrWhiteSpace(term))
            return [];

        return TokenSplit.Split(term.Trim())
            .Select(t => UnsafeTokenChars.Replace(t, ""))
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToList();
    }

    private static string EscapeTsToken(string token)
    {
        var sb = new StringBuilder(token.Length);
        foreach (var c in token)
        {
            if (char.IsLetterOrDigit(c) || c is '_' or '-' or '@' or '.')
                sb.Append(c);
        }

        return sb.Length > 0 ? sb.ToString().ToLowerInvariant() : "x";
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex TokenSplitRegex();

    [GeneratedRegex(@"[^\p{L}\p{N}@._-]", RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeTokenCharsRegex();
}
