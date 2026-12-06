using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using FluentValidation;

namespace Fakturio.Api.Validation;

public class UpdateCompanySettingsRequestValidator : AbstractValidator<UpdateCompanySettingsRequest>
{
    private static readonly HashSet<string> AllowedPaymentMethods =
        ["bank_transfer", "cash", "card", "other"];

    private static readonly HashSet<string> AllowedLegalForms =
    [
        "s.r.o.", "a.s.", "k.s.", "v.o.s.", "živnosť", "SZČO", "družstvo", "iné"
    ];

    public UpdateCompanySettingsRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Názov firmy je povinný.")
            .MaximumLength(200);

        RuleFor(x => x.LegalForm)
            .Must(f => f is null || AllowedLegalForms.Contains(f))
            .WithMessage("Právna forma musí byť jedna z: s.r.o., a.s., k.s., v.o.s., živnosť, SZČO, družstvo, iné.");

        RuleFor(x => x.Ico)
            .Must(SlovakValidators.BeValidIco)
            .WithMessage("IČO musí mať 8 číslic s platným kontrolným súčtom.");

        RuleFor(x => x.Dic)
            .Must(SlovakValidators.BeValidDic)
            .WithMessage("DIČ musí mať presne 10 číslic.");

        RuleFor(x => x.IcDph)
            .Must(SlovakValidators.BeValidIcDph)
            .WithMessage("IČ DPH musí mať formát SK + 10 číslic.");

        RuleFor(x => x.IcDph)
            .NotEmpty()
            .When(x => x.IsVatPayer == true)
            .WithMessage("IČ DPH je povinné pri platcovi DPH.");

        RuleFor(x => x.CommercialRegister).MaximumLength(500);

        RuleFor(x => x.Email)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email))
            .MaximumLength(200);

        RuleFor(x => x.InvoiceEmail)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.InvoiceEmail))
            .MaximumLength(200);

        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Website)
            .MaximumLength(300)
            .Must(BeValidAbsoluteUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.Website))
            .WithMessage("Web musí byť platná http(s) URL.");

        RuleFor(x => x.ContactPerson).MaximumLength(200);
        RuleFor(x => x.Street).MaximumLength(200);
        RuleFor(x => x.City).MaximumLength(100);

        RuleFor(x => x.PostalCode)
            .Must(SlovakValidators.BeValidPostalCode)
            .WithMessage("PSČ musí vyzerať ako 811 01.");

        RuleFor(x => x.Country)
            .Must(SlovakValidators.BeValidCountryCode)
            .WithMessage("Krajina musí byť 2-písmenový ISO kód.");

        RuleFor(x => x.BankIban)
            .Must(SlovakValidators.BeValidIban)
            .WithMessage("IBAN je neplatný.");

        RuleFor(x => x.BankBic)
            .Must(SlovakValidators.BeValidBic)
            .WithMessage("BIC/SWIFT je neplatný.");

        RuleFor(x => x.BankName).MaximumLength(100);

        RuleFor(x => x.DefaultDueDays)
            .InclusiveBetween(0, 365)
            .When(x => x.DefaultDueDays.HasValue);

        RuleFor(x => x.DefaultVatRate)
            .Must(rate => rate is null || SlovakValidators.BeAllowedVatRate(rate.Value))
            .WithMessage("Predvolená sadzba DPH musí byť 0, 5, 19 alebo 23.");

        RuleFor(x => x.DefaultCurrency)
            .Must(SlovakValidators.BeValidCurrency);

        RuleFor(x => x.InvoicePrefix)
            .MaximumLength(20)
            .Matches(@"^[A-Za-z0-9\-]*$")
            .When(x => !string.IsNullOrWhiteSpace(x.InvoicePrefix));

        RuleFor(x => x.ProformaPrefix)
            .MaximumLength(20)
            .Matches(@"^[A-Za-z0-9\-]*$")
            .When(x => !string.IsNullOrWhiteSpace(x.ProformaPrefix));

        RuleFor(x => x.CreditNotePrefix)
            .MaximumLength(20)
            .Matches(@"^[A-Za-z0-9\-]*$")
            .When(x => !string.IsNullOrWhiteSpace(x.CreditNotePrefix));

        RuleFor(x => x.DefaultPaymentMethod)
            .Must(m => m is null || AllowedPaymentMethods.Contains(m))
            .WithMessage("Spôsob platby musí byť bank_transfer, cash, card alebo other.");

        RuleFor(x => x.DefaultConstantSymbol)
            .Matches(@"^\d{1,4}$")
            .When(x => !string.IsNullOrWhiteSpace(x.DefaultConstantSymbol));

        RuleFor(x => x.DefaultInvoiceNotes).MaximumLength(2000);
        RuleFor(x => x.InvoiceFooter).MaximumLength(2000);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.InvoicePdfTemplate)
            .Must(t => t is null || InvoicePdfTemplates.All.Contains(t.Trim().ToLowerInvariant()))
            .WithMessage("Šablóna PDF musí byť classic, modern alebo compact.");

        RuleFor(x => x.LogoUrl)
            .MaximumLength(500)
            .Must(BeValidLogoUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.LogoUrl))
            .WithMessage("LogoUrl musí byť platná http(s) URL alebo cesta /uploads.");
    }

    private static bool BeValidAbsoluteUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static bool BeValidLogoUrl(string? url) =>
        (!string.IsNullOrWhiteSpace(url) && url.StartsWith("/uploads/", StringComparison.Ordinal))
        || BeValidAbsoluteUrl(url);
}

public class UpdateCompanyDefaultsRequestValidator : AbstractValidator<UpdateCompanyDefaultsRequest>
{
    private static readonly HashSet<string> AllowedPaymentMethods =
        ["bank_transfer", "cash", "card", "other"];

    public UpdateCompanyDefaultsRequestValidator()
    {
        RuleFor(x => x.DefaultDueDays)
            .InclusiveBetween(0, 365)
            .When(x => x.DefaultDueDays.HasValue);

        RuleFor(x => x.DefaultVatRate)
            .Must(rate => rate is null || SlovakValidators.BeAllowedVatRate(rate.Value));

        RuleFor(x => x.DefaultCurrency)
            .Must(SlovakValidators.BeValidCurrency);

        RuleFor(x => x.InvoicePrefix)
            .MaximumLength(20)
            .Matches(@"^[A-Za-z0-9\-]*$")
            .When(x => !string.IsNullOrWhiteSpace(x.InvoicePrefix));

        RuleFor(x => x.ProformaPrefix)
            .MaximumLength(20)
            .Matches(@"^[A-Za-z0-9\-]*$")
            .When(x => !string.IsNullOrWhiteSpace(x.ProformaPrefix));

        RuleFor(x => x.CreditNotePrefix)
            .MaximumLength(20)
            .Matches(@"^[A-Za-z0-9\-]*$")
            .When(x => !string.IsNullOrWhiteSpace(x.CreditNotePrefix));

        RuleFor(x => x.DefaultPaymentMethod)
            .Must(m => m is null || AllowedPaymentMethods.Contains(m));

        RuleFor(x => x.DefaultConstantSymbol)
            .Matches(@"^\d{1,4}$")
            .When(x => !string.IsNullOrWhiteSpace(x.DefaultConstantSymbol));

        RuleFor(x => x.DefaultInvoiceNotes).MaximumLength(2000);
        RuleFor(x => x.InvoiceFooter).MaximumLength(2000);
        RuleFor(x => x.InvoicePdfTemplate)
            .Must(t => t is null || InvoicePdfTemplates.All.Contains(t.Trim().ToLowerInvariant()))
            .WithMessage("Šablóna PDF musí byť classic, modern alebo compact.");

        RuleFor(x => x)
            .Must(HasAtLeastOneField)
            .WithMessage("Aspoň jedno predvolené pole musí byť vyplnené.");
    }

    private static bool HasAtLeastOneField(UpdateCompanyDefaultsRequest x) =>
        x.DefaultDueDays.HasValue
        || x.DefaultVatRate.HasValue
        || x.DefaultCurrency is not null
        || x.InvoicePrefix is not null
        || x.ProformaPrefix is not null
        || x.CreditNotePrefix is not null
        || x.DefaultPaymentMethod is not null
        || x.DefaultConstantSymbol is not null
        || x.DefaultInvoiceNotes is not null
        || x.InvoiceFooter is not null
        || x.InvoicePdfTemplate is not null;
}

public class UpdateCompanyBankRequestValidator : AbstractValidator<UpdateCompanyBankRequest>
{
    private static readonly HashSet<string> AllowedPaymentMethods =
        ["bank_transfer", "cash", "card", "other"];

    public UpdateCompanyBankRequestValidator()
    {
        RuleFor(x => x.BankIban)
            .Must(SlovakValidators.BeValidIban)
            .WithMessage("IBAN je neplatný.");

        RuleFor(x => x.BankBic)
            .Must(SlovakValidators.BeValidBic)
            .WithMessage("BIC/SWIFT je neplatný.");

        RuleFor(x => x.BankName).MaximumLength(100);

        RuleFor(x => x.DefaultPaymentMethod)
            .Must(m => m is null || AllowedPaymentMethods.Contains(m))
            .WithMessage("Spôsob platby musí byť bank_transfer, cash, card alebo other.");

        RuleFor(x => x.DefaultConstantSymbol)
            .Matches(@"^\d{1,4}$")
            .When(x => !string.IsNullOrWhiteSpace(x.DefaultConstantSymbol));

        RuleFor(x => x.FioBankToken).MaximumLength(256);

        RuleFor(x => x)
            .Must(HasAtLeastOneField)
            .WithMessage("Aspoň jedno bankové pole musí byť vyplnené.");
    }

    private static bool HasAtLeastOneField(UpdateCompanyBankRequest x) =>
        x.BankIban is not null
        || x.BankBic is not null
        || x.BankName is not null
        || x.DefaultPaymentMethod is not null
        || x.DefaultConstantSymbol is not null
        || x.FioBankToken is not null;
}

public class UpdateCompanyBrandingRequestValidator : AbstractValidator<UpdateCompanyBrandingRequest>
{
    public UpdateCompanyBrandingRequestValidator()
    {
        RuleFor(x => x.LogoUrl)
            .MaximumLength(500)
            .Must(BeValidLogoUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.LogoUrl))
            .WithMessage("LogoUrl musí byť platná http(s) URL alebo cesta /uploads.");

        RuleFor(x => x.Website)
            .MaximumLength(300)
            .Must(BeValidAbsoluteUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.Website))
            .WithMessage("Web musí byť platná http(s) URL.");

        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.InvoiceFooter).MaximumLength(2000);

        RuleFor(x => x)
            .Must(HasAtLeastOneField)
            .WithMessage("Aspoň jedno branding pole musí byť vyplnené.");
    }

    private static bool HasAtLeastOneField(UpdateCompanyBrandingRequest x) =>
        x.LogoUrl is not null
        || x.Website is not null
        || x.Notes is not null
        || x.InvoiceFooter is not null;

    private static bool BeValidAbsoluteUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static bool BeValidLogoUrl(string? url) =>
        (!string.IsNullOrWhiteSpace(url) && url.StartsWith("/uploads/", StringComparison.Ordinal))
        || BeValidAbsoluteUrl(url);
}

public class UpdateCompanyContactRequestValidator : AbstractValidator<UpdateCompanyContactRequest>
{
    public UpdateCompanyContactRequestValidator()
    {
        RuleFor(x => x.Email)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email))
            .MaximumLength(200);

        RuleFor(x => x.InvoiceEmail)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.InvoiceEmail))
            .MaximumLength(200);

        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.ContactPerson).MaximumLength(200);
        RuleFor(x => x.Street).MaximumLength(200);
        RuleFor(x => x.City).MaximumLength(100);

        RuleFor(x => x.PostalCode)
            .Must(SlovakValidators.BeValidPostalCode)
            .WithMessage("PSČ musí vyzerať ako 811 01.");

        RuleFor(x => x.Country)
            .Must(SlovakValidators.BeValidCountryCode)
            .WithMessage("Krajina musí byť 2-písmenový ISO kód.");

        RuleFor(x => x)
            .Must(HasAtLeastOneField)
            .WithMessage("Aspoň jedno kontaktné pole musí byť vyplnené.");
    }

    private static bool HasAtLeastOneField(UpdateCompanyContactRequest x) =>
        x.Email is not null
        || x.InvoiceEmail is not null
        || x.Phone is not null
        || x.ContactPerson is not null
        || x.Street is not null
        || x.City is not null
        || x.PostalCode is not null
        || x.Country is not null;
}
