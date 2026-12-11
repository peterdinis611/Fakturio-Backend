using Fakturio.Api.Common;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Company;
using FluentValidation;

namespace Fakturio.Api.Validation;

public class CreateInvoiceItemRequestValidator : AbstractValidator<CreateInvoiceItemRequest>
{
    public CreateInvoiceItemRequestValidator()
    {
        RuleFor(x => x.Description)
            .NotEmpty().WithMessage("Popis položky je povinný.")
            .MaximumLength(500);

        RuleFor(x => x.Unit).MaximumLength(20);

        RuleFor(x => x.Quantity)
            .GreaterThan(0).WithMessage("Množstvo musí byť väčšie ako nula.")
            .LessThanOrEqualTo(1_000_000);

        RuleFor(x => x.UnitPrice)
            .GreaterThanOrEqualTo(0).WithMessage("Jednotková cena nemôže byť záporná.")
            .LessThanOrEqualTo(10_000_000);

        RuleFor(x => x.VatRate)
            .Must(rate => rate is null || SlovakValidators.BeAllowedVatRate(rate.Value))
            .WithMessage("Sadzba DPH musí byť 0, 5, 19 alebo 23.");
    }
}

public class CreateInvoiceRequestValidator : AbstractValidator<CreateInvoiceRequest>
{
    public CreateInvoiceRequestValidator()
    {
        RuleFor(x => x.CustomerId)
            .NotEmpty().WithMessage("Zákazník je povinný.");

        RuleFor(x => x.Items)
            .NotNull().WithMessage("Položky sú povinné.")
            .Must(items => items is { Count: > 0 })
            .WithMessage("Pridaj aspoň jednu položku faktúry.")
            .Must(items => items is null || items.Count <= 200)
            .WithMessage("Maximálne 200 položiek na faktúru.");

        RuleForEach(x => x.Items)
            .SetValidator(new CreateInvoiceItemRequestValidator());

        RuleFor(x => x.DueDate)
            .GreaterThanOrEqualTo(x => x.IssueDate ?? DateOnly.FromDateTime(DateTime.UtcNow))
            .When(x => x.DueDate.HasValue)
            .WithMessage("Splatnosť nemôže byť pred dátumom vystavenia.");

        RuleFor(x => x.DeliveryDate)
            .LessThanOrEqualTo(x => x.IssueDate ?? DateOnly.FromDateTime(DateTime.UtcNow))
            .When(x => x.DeliveryDate.HasValue)
            .WithMessage("Dátum dodania nemôže byť po dátume vystavenia.");

        RuleFor(x => x.Currency)
            .Must(SlovakValidators.BeValidCurrency)
            .WithMessage("Mena musí byť 3-písmenový ISO kód.");

        RuleFor(x => x.VariableSymbol)
            .Must(SlovakValidators.BeValidVariableSymbol)
            .WithMessage("Variabilný symbol musí mať 1–10 číslic.");

        RuleFor(x => x.ConstantSymbol)
            .Matches(@"^\d{1,4}$")
            .When(x => !string.IsNullOrWhiteSpace(x.ConstantSymbol))
            .WithMessage("Konštantný symbol musí mať 1–4 číslice.");

        RuleFor(x => x.SpecificSymbol)
            .Must(SlovakValidators.BeValidVariableSymbol)
            .WithMessage("Špecifický symbol musí mať 1–10 číslic.");

        RuleFor(x => x.PaymentMethod)
            .Must(m => m is null || AllowedPaymentMethods.Contains(m))
            .WithMessage("Spôsob platby musí byť bank_transfer, cash, card alebo other.");

        RuleFor(x => x.BankIban)
            .Must(SlovakValidators.BeValidIban)
            .WithMessage("IBAN je neplatný.");

        RuleFor(x => x.BankBic)
            .Must(SlovakValidators.BeValidBic)
            .WithMessage("BIC/SWIFT je neplatný.");

        RuleFor(x => x.Notes).MaximumLength(2000);

        RuleFor(x => x.Status)
            .Must(s => s is null or InvoiceStatus.Draft or InvoiceStatus.Issued)
            .WithMessage("Nové faktúry môžu byť len Draft alebo Issued.");

        RuleFor(x => x.DocumentType)
            .Must(t => t is null
                or InvoiceDocumentType.Invoice
                or InvoiceDocumentType.Proforma
                or InvoiceDocumentType.Quote
                or InvoiceDocumentType.DeliveryNote
                or InvoiceDocumentType.SalesOrder)
            .WithMessage(
                "Nové doklady: Invoice, Proforma, Quote, DeliveryNote, SalesOrder. Dobropis cez credit-note endpoint.");
    }

    private static readonly HashSet<string> AllowedPaymentMethods =
        ["bank_transfer", "cash", "card", "other"];
}

public class BulkCreateInvoicesRequestValidator : AbstractValidator<BulkCreateInvoicesRequest>
{
    public BulkCreateInvoicesRequestValidator()
    {
        RuleFor(x => x.Invoices)
            .NotNull().WithMessage("Zoznam faktúr je povinný.")
            .Must(list => list is { Count: > 0 })
            .WithMessage("Pridaj aspoň jednu faktúru.")
            .Must(list => list is null || list.Count <= 50)
            .WithMessage("Maximálne 50 faktúr naraz.");

        RuleForEach(x => x.Invoices)
            .SetValidator(new CreateInvoiceRequestValidator());
    }
}

public class BulkDeleteInvoicesRequestValidator : AbstractValidator<BulkDeleteInvoicesRequest>
{
    public BulkDeleteInvoicesRequestValidator()
    {
        RuleFor(x => x.Ids)
            .NotNull().WithMessage("Zoznam ID je povinný.")
            .Must(list => list is { Count: > 0 })
            .WithMessage("Vyber aspoň jednu faktúru.")
            .Must(list => list is null || list.Count <= 50)
            .WithMessage("Maximálne 50 faktúr naraz.")
            .Must(list => list is null || list.Distinct().Count() == list.Count)
            .WithMessage("ID faktúr musia byť unikátne.");

        RuleForEach(x => x.Ids).NotEmpty();
    }
}

public class UpdateInvoiceRequestValidator : AbstractValidator<UpdateInvoiceRequest>
{
    public UpdateInvoiceRequestValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();

        RuleFor(x => x.Items)
            .NotNull()
            .Must(items => items is { Count: > 0 })
            .WithMessage("Pridaj aspoň jednu položku faktúry.")
            .Must(items => items is null || items.Count <= 200)
            .WithMessage("Maximálne 200 položiek na faktúru.");

        RuleForEach(x => x.Items)
            .SetValidator(new CreateInvoiceItemRequestValidator());

        RuleFor(x => x.DueDate)
            .GreaterThanOrEqualTo(x => x.IssueDate)
            .WithMessage("Splatnosť nemôže byť pred dátumom vystavenia.");

        RuleFor(x => x.DeliveryDate)
            .LessThanOrEqualTo(x => x.IssueDate)
            .When(x => x.DeliveryDate.HasValue)
            .WithMessage("Dátum dodania nemôže byť po dátume vystavenia.");

        RuleFor(x => x.Currency)
            .Must(SlovakValidators.BeValidCurrency)
            .WithMessage("Mena musí byť 3-písmenový ISO kód.");

        RuleFor(x => x.VariableSymbol)
            .Must(SlovakValidators.BeValidVariableSymbol)
            .WithMessage("Variabilný symbol musí mať 1–10 číslic.");

        RuleFor(x => x.ConstantSymbol)
            .Matches(@"^\d{1,4}$")
            .When(x => !string.IsNullOrWhiteSpace(x.ConstantSymbol));

        RuleFor(x => x.SpecificSymbol)
            .Must(SlovakValidators.BeValidVariableSymbol);

        RuleFor(x => x.PaymentMethod)
            .Must(m => m is null || AllowedPaymentMethods.Contains(m))
            .WithMessage("Spôsob platby musí byť bank_transfer, cash, card alebo other.");

        RuleFor(x => x.BankIban).Must(SlovakValidators.BeValidIban);
        RuleFor(x => x.BankBic).Must(SlovakValidators.BeValidBic);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }

    private static readonly HashSet<string> AllowedPaymentMethods =
        ["bank_transfer", "cash", "card", "other"];
}

public class UpdateInvoiceStatusRequestValidator : AbstractValidator<UpdateInvoiceStatusRequest>
{
    public UpdateInvoiceStatusRequestValidator()
    {
        RuleFor(x => x.Status)
            .IsInEnum()
            .WithMessage("Neplatný stav faktúry.");
    }
}

public class MarkInvoicePaidRequestValidator : AbstractValidator<MarkInvoicePaidRequest>
{
    public MarkInvoicePaidRequestValidator()
    {
        RuleFor(x => x.PaidAt)
            .LessThanOrEqualTo(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)))
            .When(x => x.PaidAt.HasValue)
            .WithMessage("Dátum úhrady nemôže byť príliš v budúcnosti.");
    }
}

public class CancelInvoiceRequestValidator : AbstractValidator<CancelInvoiceRequest>
{
    public CancelInvoiceRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Dôvod zrušenia je povinný.")
            .MinimumLength(3).WithMessage("Dôvod zrušenia musí mať aspoň 3 znaky.")
            .MaximumLength(500);
    }
}

public class CreateCreditNoteRequestValidator : AbstractValidator<CreateCreditNoteRequest>
{
    public CreateCreditNoteRequestValidator()
    {
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.DueDate)
            .GreaterThanOrEqualTo(x => x.IssueDate ?? DateOnly.FromDateTime(DateTime.UtcNow))
            .When(x => x.DueDate.HasValue && x.IssueDate.HasValue)
            .WithMessage("Splatnosť nemôže byť pred dátumom vystavenia.");

        RuleForEach(x => x.Items)
            .SetValidator(new CreateInvoiceItemRequestValidator())
            .When(x => x.Items is { Count: > 0 });
    }
}

public class SendInvoiceEmailRequestValidator : AbstractValidator<SendInvoiceEmailRequest>
{
    public SendInvoiceEmailRequestValidator()
    {
        RuleFor(x => x.To)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.To))
            .WithMessage("Neplatný e-mail príjemcu.")
            .WithErrorCode(ErrorCodes.InvalidEmail);

        RuleFor(x => x.Subject)
            .MaximumLength(200)
            .When(x => x.Subject is not null);

        RuleFor(x => x.Message)
            .MaximumLength(4000)
            .When(x => x.Message is not null);
    }
}

public class FinalizeProformaRequestValidator : AbstractValidator<FinalizeProformaRequest>
{
    public FinalizeProformaRequestValidator()
    {
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.DueDate)
            .GreaterThanOrEqualTo(x => x.IssueDate ?? DateOnly.FromDateTime(DateTime.UtcNow))
            .When(x => x.DueDate.HasValue)
            .WithMessage("Splatnosť nemôže byť pred dátumom vystavenia.");
    }
}

public class RecordPaymentRequestValidator : AbstractValidator<RecordPaymentRequest>
{
    public RecordPaymentRequestValidator()
    {
        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .When(x => x.Amount.HasValue)
            .WithMessage("Suma platby musí byť väčšia ako nula.");

        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Counterparty).MaximumLength(200);
        RuleFor(x => x.VariableSymbol).MaximumLength(20);
        RuleFor(x => x.Source).MaximumLength(32);
    }
}

public class AllocatePaymentRequestValidator : AbstractValidator<AllocatePaymentRequest>
{
    public AllocatePaymentRequestValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .When(x => x.Amount.HasValue);
    }
}

public class ConvertDocumentRequestValidator : AbstractValidator<ConvertDocumentRequest>
{
    public ConvertDocumentRequestValidator()
    {
        RuleFor(x => x.DocumentType)
            .Must(t => t is InvoiceDocumentType.Invoice
                or InvoiceDocumentType.DeliveryNote
                or InvoiceDocumentType.SalesOrder)
            .WithMessage("Cieľ musí byť objednávka, dodací list alebo faktúra.");
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public class SetPeriodLockRequestValidator : AbstractValidator<SetPeriodLockRequest>
{
    public SetPeriodLockRequestValidator()
    {
        RuleFor(x => x.Through)
            .Must(AccountingPeriod.IsMonthEnd)
            .WithMessage("Dátum uzávierky musí byť posledný deň mesiaca.");
    }
}
