using Fakturio.Api.Models;

namespace Fakturio.Api.Dtos;

public record CreateInvoiceItemRequest(
    string Description,
    string? Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal? VatRate
);

public record CreateInvoiceRequest(
    Guid CustomerId,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    DateOnly? DeliveryDate,
    string? Currency,
    string? VariableSymbol,
    string? ConstantSymbol,
    string? SpecificSymbol,
    string? PaymentMethod,
    string? BankIban,
    string? BankBic,
    string? Notes,
    InvoiceStatus? Status,
    InvoiceDocumentType? DocumentType,
    DocumentFlow? Flow,
    IReadOnlyList<CreateInvoiceItemRequest> Items
);

public record BulkCreateInvoicesRequest(
    IReadOnlyList<CreateInvoiceRequest> Invoices
);

public record BulkCreateInvoiceResult(
    int Index,
    bool Success,
    Guid? InvoiceId,
    string? Number,
    string? Error,
    string? ErrorCode
);

public record BulkCreateInvoicesResponse(
    int Created,
    int Failed,
    IReadOnlyList<BulkCreateInvoiceResult> Results
);

public record BulkDeleteInvoicesRequest(
    IReadOnlyList<Guid> Ids
);

public record BulkDeleteInvoiceResult(
    Guid Id,
    bool Success,
    string? Number,
    string? Error,
    string? ErrorCode
);

public record BulkDeleteInvoicesResponse(
    int Deleted,
    int Failed,
    IReadOnlyList<BulkDeleteInvoiceResult> Results
);

public record UpdateInvoiceRequest(
    Guid CustomerId,
    DateOnly IssueDate,
    DateOnly DueDate,
    DateOnly? DeliveryDate,
    string? Currency,
    string? VariableSymbol,
    string? ConstantSymbol,
    string? SpecificSymbol,
    string? PaymentMethod,
    string? BankIban,
    string? BankBic,
    string? Notes,
    IReadOnlyList<CreateInvoiceItemRequest> Items,
    DateTime? ExpectedUpdatedAt = null
);

public record UpdateInvoiceStatusRequest(InvoiceStatus Status);

public record MarkInvoicePaidRequest(DateOnly? PaidAt);

public record CancelInvoiceRequest(string Reason);

public record CreateCreditNoteRequest(
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string? Notes,
    IReadOnlyList<CreateInvoiceItemRequest>? Items
);

public record FinalizeProformaRequest(
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string? Notes
);

public record InvoiceItemResponse(
    Guid Id,
    string Description,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal VatRate,
    decimal Subtotal,
    decimal VatAmount,
    decimal Total,
    int SortOrder
);

public record InvoiceListItemResponse(
    Guid Id,
    string Number,
    InvoiceDocumentType DocumentType,
    DocumentFlow Flow,
    InvoiceStatus Status,
    Guid CustomerId,
    string CustomerName,
    DateOnly IssueDate,
    DateOnly DueDate,
    DateOnly? PaidAt,
    string Currency,
    decimal Total,
    bool IsOverdue,
    int? DaysUntilDue,
    Guid? RelatedInvoiceId,
    string? RelatedInvoiceNumber,
    DateTime CreatedAt,
    decimal AmountPaid,
    decimal AmountOutstanding
);

public record InvoicePartyResponse(
    string Name,
    string? Ico,
    string? Dic,
    string? IcDph,
    string? Email,
    string? Street,
    string? City,
    string? PostalCode,
    string? Country
);

public record InvoiceResponse(
    Guid Id,
    string Number,
    InvoiceDocumentType DocumentType,
    DocumentFlow Flow,
    InvoiceStatus Status,
    Guid CustomerId,
    InvoicePartyResponse Customer,
    InvoicePartyResponse? Seller,
    bool SellerIsVatPayer,
    DateOnly IssueDate,
    DateOnly DueDate,
    DateOnly? DeliveryDate,
    DateOnly? PaidAt,
    string? CancelReason,
    DateOnly? CancelledAt,
    DateTime? LastReminderSentAt,
    int ReminderCount,
    string Currency,
    string? VariableSymbol,
    string? ConstantSymbol,
    string? SpecificSymbol,
    string? PaymentMethod,
    string? BankIban,
    string? BankBic,
    string? Notes,
    Guid? RelatedInvoiceId,
    string? RelatedInvoiceNumber,
    decimal Subtotal,
    decimal VatTotal,
    decimal Total,
    bool IsOverdue,
    int? DaysUntilDue,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    bool IsReverseCharge,
    IReadOnlyList<InvoiceItemResponse> Items,
    decimal AmountPaid,
    decimal AmountOutstanding,
    decimal FxDifferenceEur
);

public record InvoiceStatusResponse(
    Guid Id,
    string Number,
    InvoiceDocumentType DocumentType,
    InvoiceStatus Status,
    DateOnly? PaidAt,
    string? CancelReason,
    DateOnly? CancelledAt,
    decimal AmountPaid,
    decimal AmountOutstanding
);

public record InvoiceStatsResponse(
    DateOnly? From,
    DateOnly? To,
    int TotalCount,
    int DraftCount,
    int IssuedCount,
    int PaidCount,
    int OverdueCount,
    int CancelledCount,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    decimal OverdueAmount,
    string Currency
);

public record InvoiceReminderItemResponse(
    Guid Id,
    string Number,
    InvoiceDocumentType DocumentType,
    InvoiceStatus Status,
    Guid CustomerId,
    string CustomerName,
    string? CustomerEmail,
    DateOnly IssueDate,
    DateOnly DueDate,
    string Currency,
    decimal Total,
    decimal AmountPaid,
    decimal AmountOutstanding,
    bool IsOverdue,
    int DaysUntilDue,
    int ReminderCount,
    DateTime? LastReminderSentAt
);

public record SyncOverdueResponse(int UpdatedCount);
