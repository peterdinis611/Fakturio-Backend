namespace Fakturio.Api.Dtos;

public record CreateCompanyInviteRequest(
    string Email,
    string? Role = null
);

public record CompanyInviteResponse(
    Guid Id,
    string Email,
    string Role,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    DateTime? AcceptedAt,
    string? AcceptPath
);

public record AcceptCompanyInviteRequest(
    string Token,
    string? Password = null,
    string? FirstName = null,
    string? LastName = null
);

public record CompanyInvitePreviewResponse(
    string CompanyName,
    string Email,
    string Role,
    DateTime ExpiresAt,
    bool Expired,
    bool AlreadyAccepted,
    bool UserExists
);
