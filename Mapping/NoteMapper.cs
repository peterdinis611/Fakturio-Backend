using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Notes;

namespace Fakturio.Api.Mapping;

public static class NoteMapper
{
    public static NoteResponse ToResponse(Note note) =>
        new(
            note.Id,
            note.Title,
            note.Body,
            note.BodyFormat,
            note.IsPinned,
            note.CreatedAt,
            note.UpdatedAt);

    public static Note FromCreate(CreateNoteRequest request)
    {
        var format = NoteBodyFormats.Normalize(request.BodyFormat);
        return new()
        {
            Title = request.Title.Trim(),
            Body = PersistBody(request.Body, format),
            BodyFormat = format,
            IsPinned = request.IsPinned ?? false,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
    }

    public static void ApplyUpdate(Note note, UpdateNoteRequest request)
    {
        if (request.Title is not null)
            note.Title = request.Title.Trim();

        var previousFormat = note.BodyFormat;
        var format = request.BodyFormat is not null
            ? NoteBodyFormats.Normalize(request.BodyFormat)
            : previousFormat;

        if (request.BodyFormat is not null)
            note.BodyFormat = format;

        if (request.Body is not null)
        {
            note.Body = PersistBody(request.Body, format);
        }
        else if (!string.Equals(previousFormat, format, StringComparison.Ordinal))
        {
            // Format flipped without a new body — re-sanitize stored content for the target format.
            note.Body = PersistBody(note.Body, format);
        }

        if (request.IsPinned.HasValue)
            note.IsPinned = request.IsPinned.Value;
        note.UpdatedAt = DateTime.UtcNow;
    }

    private static string PersistBody(string? body, string format) =>
        string.Equals(format, NoteBodyFormats.Markdown, StringComparison.Ordinal)
            ? NoteMarkdownSanitizer.Sanitize(body)
            : NoteHtmlSanitizer.Sanitize(body);
}
