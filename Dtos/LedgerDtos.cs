using Fakturio.Api.Models;

namespace Fakturio.Api.Dtos;

public record RecordPaymentRequest(
    decimal? Amount,
    DateOnly? PaidAt,
    string? VariableSymbol,
    string? Note,
    string? Counterparty,
    string Source = "manual",
    string? ExternalRef = null
);

public record AllocatePaymentRequest(
    Guid InvoiceId,
    decimal? Amount
);

public record InvoicePaymentResponse(
    Guid Id,
    Guid? InvoiceId,
    string? InvoiceNumber,
    decimal Amount,
    string Currency,
    DateOnly PaidAt,
    string? VariableSymbol,
    string? Counterparty,
    string? Note,
    string Source,
    bool Unallocated,
    decimal? UnitsPerEur,
    decimal? IssueUnitsPerEur,
    decimal? FxDifferenceEur,
    DateTime CreatedAt,
    bool FxPending
);

public record RefreshFxResponse(
    InvoicePaymentResponse Payment,
    string? FxWarning
);

public record RecordPaymentResponse(
    InvoicePaymentResponse Payment,
    InvoicePaymentResponse? Overpayment,
    InvoiceStatusResponse Invoice,
    decimal AmountOutstanding,
    string? FxWarning
);

public record ConvertDocumentRequest(
    InvoiceDocumentType DocumentType,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string? Notes
);

public record SetPeriodLockRequest(DateOnly Through);

public record PeriodLockResponse(DateOnly? LockedThrough);

public record ReverseChargeCountryTotal(
    string Country,
    decimal ReferenceVatRate,
    int InvoiceCount,
    decimal TaxBase
);
