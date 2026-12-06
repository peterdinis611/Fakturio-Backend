using Fakturio.Api.Dtos;
using FluentValidation;

namespace Fakturio.Api.Validation;

public sealed class PaymentImportPreviewRequestValidator
    : AbstractValidator<PaymentImportPreviewRequest>
{
    public PaymentImportPreviewRequestValidator()
    {
        RuleFor(x => x.CsvText)
            .NotEmpty().WithMessage("CSV text je povinný.")
            .MaximumLength(2_000_000);
    }
}

public sealed class PaymentImportConfirmRequestValidator
    : AbstractValidator<PaymentImportConfirmRequest>
{
    public PaymentImportConfirmRequestValidator()
    {
        RuleFor(x => x.Rows)
            .NotEmpty().WithMessage("Aspoň jeden riadok je povinný.")
            .Must(rows => rows.Count <= 500)
            .WithMessage("Naraz možno potvrdiť najviac 500 riadkov.");

        RuleForEach(x => x.Rows).ChildRules(row =>
        {
            row.RuleFor(r => r.InvoiceId).NotEmpty();
            row.RuleFor(r => r.VariableSymbol)
                .NotEmpty()
                .WithMessage("Na potvrdenie zhody je potrebný variabilný symbol.");
        });
    }
}
