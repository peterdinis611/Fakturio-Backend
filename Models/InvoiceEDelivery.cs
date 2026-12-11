namespace Fakturio.Api.Models;

/// <summary>Outbound/inbound e-invoice delivery attempt (MF SR or Peppol).</summary>
public class InvoiceEDelivery : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public EDeliveryChannel Channel { get; set; }
    public EDeliveryDirection Direction { get; set; } = EDeliveryDirection.Outbound;
    public EDeliveryStatus Status { get; set; } = EDeliveryStatus.Queued;
    public EDeliveryFormat Format { get; set; } = EDeliveryFormat.Ubl21;

    /// <summary>Local correlation id (message / attempt).</summary>
    public Guid MessageId { get; set; } = Guid.NewGuid();

    /// <summary>Provider document id (MF invoice UUID, Peppol providerDocumentId, …).</summary>
    public string? ExternalId { get; set; }

    /// <summary>Peppol participant id of the counterparty (e.g. 0245:DIČ).</summary>
    public string? ParticipantId { get; set; }

    public bool IsTest { get; set; }
    public string? Mode { get; set; }
    public string? Detail { get; set; }
    public string? ErrorMessage { get; set; }

    /// <summary>Truncated provider response for debugging.</summary>
    public string? ProviderResponse { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
}
