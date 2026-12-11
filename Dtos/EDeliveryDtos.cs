using Fakturio.Api.Models;
using Fakturio.Api.Services.Invoices;

namespace Fakturio.Api.Dtos;

public record UpdateCompanyEInvoiceSettingsRequest(
    int? MfEinvoiceUserId,
    string? MfEinvoicePrivateKeyPem,
    bool? MfEinvoiceUseDev,
    bool? ClearMfPrivateKey,
    string? PeppolParticipantId,
    string? PeppolClientId,
    string? PeppolClientSecret,
    bool? ClearPeppolClientSecret
);

public record CompanyEInvoiceSettingsResponse(
    int? MfEinvoiceUserId,
    bool HasMfPrivateKey,
    bool MfEinvoiceUseDev,
    string? PeppolParticipantId,
    string? PeppolClientId,
    bool HasPeppolClientSecret,
    bool MfReady,
    bool PeppolReady,
    /// <summary>True when AccessPointBaseUrl or SandboxSendEnabled is set in appsettings.</summary>
    bool PeppolSendConfigured,
    string PeppolSendMode,
    /// <summary>Feature flag — when false, send/setup is coming later.</summary>
    bool FeatureEnabled,
    string ComingSoonMessage
);

public record MfEinvoiceKeyPairResponse(
    string PrivateKeyPem,
    string PublicKeyPem
);

public record MfEinvoiceSendRequest(
    Guid InvoiceId,
    bool Test = false
);

public record MfEinvoiceSendResponse(
    Guid DeliveryId,
    Guid MessageId,
    Guid InvoiceId,
    string Status,
    string? ExternalId,
    string Mode,
    string Detail,
    bool IsTest
);

public record MfEinvoiceInboxItem(
    string? Id,
    string? Format,
    string? CustomerName,
    string? SupplierName,
    string? CustomerIco,
    string? SupplierIco,
    string? IssueDate,
    bool Test
);

public record MfEinvoiceInboxResponse(
    IReadOnlyList<MfEinvoiceInboxItem> Invoices,
    string Source
);

public record EDeliveryItemResponse(
    Guid Id,
    Guid? InvoiceId,
    string Channel,
    string Direction,
    string Status,
    string Format,
    Guid MessageId,
    string? ExternalId,
    string? ParticipantId,
    bool IsTest,
    string? Mode,
    string? Detail,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? CompletedAt
);

public record EDeliveryListResponse(IReadOnlyList<EDeliveryItemResponse> Items);

public record UblValidationResponse(
    bool IsValid,
    IReadOnlyList<UblValidationIssueDto> Issues
);

public record UblValidationIssueDto(string Code, string Message, string Severity);

public static class EDeliveryMapper
{
    public static EDeliveryItemResponse ToResponse(InvoiceEDelivery e) => new(
        e.Id,
        e.InvoiceId,
        e.Channel.ToString(),
        e.Direction.ToString(),
        e.Status.ToString(),
        e.Format.ToString(),
        e.MessageId,
        e.ExternalId,
        e.ParticipantId,
        e.IsTest,
        e.Mode,
        e.Detail,
        e.ErrorMessage,
        e.CreatedAt,
        e.UpdatedAt,
        e.CompletedAt);

    public static UblValidationResponse ToResponse(UblValidationResult r) => new(
        r.IsValid,
        r.Issues.Select(i => new UblValidationIssueDto(i.Code, i.Message, i.Severity)).ToList());
}
