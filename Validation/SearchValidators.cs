using Fakturio.Api.Dtos;
using Fakturio.Api.Services.Common;
using FluentValidation;

namespace Fakturio.Api.Validation;

public class SearchRequestValidator : AbstractValidator<SearchRequest>
{
    public SearchRequestValidator()
    {
        RuleFor(x => x.Query)
            .NotEmpty().WithMessage("Vyhľadávací výraz je povinný.")
            .MinimumLength(ServiceGuards.DefaultMinSearchLength)
            .MaximumLength(ServiceGuards.DefaultMaxSearchLength);

        RuleFor(x => x.Limit)
            .InclusiveBetween(1, 50);

        RuleFor(x => x.Types)
            .Must(t => t is null || t != SearchEntityType.None)
            .WithMessage("Vyber aspoň jeden typ vyhľadávania.");

        RuleFor(x => x.InvoiceStatus)
            .IsInEnum()
            .When(x => x.InvoiceStatus.HasValue);
    }
}
