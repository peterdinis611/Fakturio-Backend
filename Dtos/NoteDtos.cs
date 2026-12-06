namespace Fakturio.Api.Dtos;

public record NoteResponse(
    Guid Id,
    string Title,
    string Body,
    string BodyFormat,
    bool IsPinned,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

public record CreateNoteRequest(
    string Title,
    string? Body,
    string? BodyFormat,
    bool? IsPinned
);

public record UpdateNoteRequest(
    string? Title,
    string? Body,
    string? BodyFormat,
    bool? IsPinned
);
