namespace Fakturio.Api.Models;

public static class CompanyRoles
{
    public const string Owner = "Owner";
    public const string Admin = "Admin";
    public const string Member = "Member";

    public static bool IsValid(string? role) =>
        role is Owner or Admin or Member;
}

public class CompanyMembership
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid CompanyId { get; set; }
    public string Role { get; set; } = CompanyRoles.Member;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public AppUser? User { get; set; }
    public CompanySettings? Company { get; set; }
}
