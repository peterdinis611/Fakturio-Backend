namespace Fakturio.Api.Dtos;

public record ExpenseOcrLineSuggestion(
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal VatRate);

public record ExpenseOcrResponse(
    string? SupplierName,
    string? SupplierIco,
    string? SupplierDic,
    string? SupplierIcDph,
    string? InvoiceNumber,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string Currency,
    decimal? Subtotal,
    decimal? VatTotal,
    decimal? Total,
    IReadOnlyList<ExpenseOcrLineSuggestion> Lines,
    string Engine,
    string? RawTextExcerpt);
