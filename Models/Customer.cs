namespace Fakturio.Api.Models;

public class Customer : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Ico { get; set; }
    public string? Dic { get; set; }
    public string? IcDph { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }
    public string Country { get; set; } = "SK";

    /// <summary>Peppol participant id of the customer (e.g. 0245:DIČ).</summary>
    public string? PeppolParticipantId { get; set; }

    /// <summary>Public-sector / B2G counterparty — e-invoice often required.</summary>
    public bool IsPublicSector { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Invoice> Invoices { get; set; } = [];
}
