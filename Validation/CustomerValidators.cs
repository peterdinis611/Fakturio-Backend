using Fakturio.Api.Dtos;
using FluentValidation;

namespace Fakturio.Api.Validation;

public class CreateCustomerRequestValidator : AbstractValidator<CreateCustomerRequest>
{
    public CreateCustomerRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Názov je povinný.")
            .MaximumLength(200);

        RuleFor(x => x.Ico)
            .Must(SlovakValidators.BeValidIco)
            .WithMessage("IČO musí mať 8 číslic s platným kontrolným súčtom.");

        RuleFor(x => x.Dic)
            .Must(SlovakValidators.BeValidDic)
            .WithMessage("DIČ musí mať presne 10 číslic.");

        RuleFor(x => x.IcDph)
            .Must(SlovakValidators.BeValidIcDph)
            .WithMessage("IČ DPH musí mať formát SK + 10 číslic.");

        RuleFor(x => x.Email)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email))
            .MaximumLength(200);

        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Street).MaximumLength(200);
        RuleFor(x => x.City).MaximumLength(100);

        RuleFor(x => x.PostalCode)
            .Must(SlovakValidators.BeValidPostalCode)
            .WithMessage("PSČ musí vyzerať ako 811 01.");

        RuleFor(x => x.Country)
            .Must(SlovakValidators.BeValidCountryCode)
            .WithMessage("Krajina musí byť 2-písmenový ISO kód.");
    }
}

public class UpdateCustomerRequestValidator : AbstractValidator<UpdateCustomerRequest>
{
    public UpdateCustomerRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Názov je povinný.")
            .MaximumLength(200);

        RuleFor(x => x.Ico)
            .Must(SlovakValidators.BeValidIco)
            .WithMessage("IČO musí mať 8 číslic s platným kontrolným súčtom.");

        RuleFor(x => x.Dic)
            .Must(SlovakValidators.BeValidDic)
            .WithMessage("DIČ musí mať presne 10 číslic.");

        RuleFor(x => x.IcDph)
            .Must(SlovakValidators.BeValidIcDph)
            .WithMessage("IČ DPH musí mať formát SK + 10 číslic.");

        RuleFor(x => x.Email)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email))
            .MaximumLength(200);

        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Street).MaximumLength(200);
        RuleFor(x => x.City).MaximumLength(100);

        RuleFor(x => x.PostalCode)
            .Must(SlovakValidators.BeValidPostalCode)
            .WithMessage("PSČ musí vyzerať ako 811 01.");

        RuleFor(x => x.Country)
            .Must(SlovakValidators.BeValidCountryCode)
            .WithMessage("Krajina musí byť 2-písmenový ISO kód.");
    }
}
