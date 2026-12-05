namespace Fakturio.Api.Models;

/// <summary>
/// National bank directory row (NBS SK / ČNB CZ). Seeded from Data/bank-codes-*.json.
/// </summary>
public class BankCode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>ISO country — SK or CZ.</summary>
    public string Country { get; set; } = "SK";

    /// <summary>4-digit national bank code.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Bic { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
