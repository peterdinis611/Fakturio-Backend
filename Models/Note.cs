namespace Fakturio.Api.Models;

public class Note : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    /// <summary>Storage format for <see cref="Body"/>: <c>html</c> (TipTap) or <c>markdown</c>.</summary>
    public string BodyFormat { get; set; } = NoteBodyFormats.Html;
    public bool IsPinned { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public static class NoteBodyFormats
{
    public const string Html = "html";
    public const string Markdown = "markdown";

    public static bool IsKnown(string? value) =>
        string.Equals(value, Html, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Markdown, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? value) =>
        string.Equals(value, Markdown, StringComparison.OrdinalIgnoreCase)
            ? Markdown
            : Html;
}
