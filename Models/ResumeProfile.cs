namespace Fakturio.Api.Models;

public class ResumeProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Owning user — one profile per account.</summary>
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Headline { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public string Skills { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
