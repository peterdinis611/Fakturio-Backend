namespace Fakturio.Api.Services.Notes;

/// <summary>Light cleanup for markdown note bodies (no HTML sanitizer — that would mangle MD syntax).</summary>
public static class NoteMarkdownSanitizer
{
    public static string Sanitize(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return string.Empty;

        // Strip NULs and normalize newlines; TanStack Markdown escapes raw HTML on render.
        return markdown
            .Replace("\0", string.Empty, StringComparison.Ordinal)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
    }
}
