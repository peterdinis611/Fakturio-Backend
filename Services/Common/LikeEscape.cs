using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Common;

/// <summary>
/// Escape LIKE wildcards so user input cannot broaden EF <c>Contains</c> / LIKE matches.
/// </summary>
public static class LikeEscape
{
    public const char EscapeChar = '\\';

    public static string Escape(string term) =>
        term
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>Case-insensitive contains with escaped wildcards (SQLite / Postgres).</summary>
    public static bool ContainsSafe(string? haystack, string term)
    {
        if (haystack is null)
            return false;
        var pattern = $"%{Escape(term)}%";
        // Evaluated in-memory only — prefer EF.Functions.Like in queries.
        return haystack.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    public static FormattableString Pattern(string term) =>
        $"%{Escape(term)}%";

    public static bool EfLike(string? column, string term) =>
        column != null && EF.Functions.Like(column, $"%{Escape(term)}%", "\\");
}
