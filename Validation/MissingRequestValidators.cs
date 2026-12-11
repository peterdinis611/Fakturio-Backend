using Fakturio.Api.Dtos;
using FluentValidation;

namespace Fakturio.Api.Validation;

public sealed class PeppolSendRequestValidator : AbstractValidator<PeppolSendRequest>
{
    public PeppolSendRequestValidator()
    {
        RuleFor(x => x.InvoiceId)
            .NotEmpty()
            .WithMessage("Faktúra je povinná.");
        RuleFor(x => x.ParticipantId)
            .MaximumLength(200)
            .WithMessage("ParticipantId môže mať najviac 200 znakov.")
            .When(x => x.ParticipantId is not null);
    }
}

public sealed class MfEinvoiceSendRequestValidator : AbstractValidator<MfEinvoiceSendRequest>
{
    public MfEinvoiceSendRequestValidator()
    {
        RuleFor(x => x.InvoiceId)
            .NotEmpty()
            .WithMessage("Faktúra je povinná.");
    }
}

public sealed class UpdateCompanyEInvoiceSettingsRequestValidator
    : AbstractValidator<UpdateCompanyEInvoiceSettingsRequest>
{
    public UpdateCompanyEInvoiceSettingsRequestValidator()
    {
        RuleFor(x => x.MfEinvoiceUserId)
            .GreaterThan(0)
            .When(x => x.MfEinvoiceUserId.HasValue)
            .WithMessage("MF User ID musí byť kladné číslo.");
        RuleFor(x => x.PeppolParticipantId)
            .MaximumLength(64)
            .When(x => x.PeppolParticipantId is not null);
        RuleFor(x => x.PeppolClientId)
            .MaximumLength(200)
            .When(x => x.PeppolClientId is not null);
        RuleFor(x => x.MfEinvoicePrivateKeyPem)
            .MaximumLength(16000)
            .When(x => x.MfEinvoicePrivateKeyPem is not null);
    }
}

public sealed class PasswordCheckRequestValidator : AbstractValidator<PasswordCheckRequest>
{
    public PasswordCheckRequestValidator()
    {
        RuleFor(x => x.Password)
            .NotEmpty()
            .WithMessage("Heslo je povinné.")
            .MaximumLength(128)
            .WithMessage("Heslo môže mať najviac 128 znakov.");
    }
}

public sealed class SetPublicLinkRequestValidator : AbstractValidator<SetPublicLinkRequest>
{
    public SetPublicLinkRequestValidator()
    {
        RuleFor(x => x.ExpiresInDays)
            .InclusiveBetween(1, 365)
            .WithMessage("Platnosť odkazu musí byť 1–365 dní.")
            .When(x => x.ExpiresInDays.HasValue);
    }
}

public sealed class SwitchCompanyRequestValidator : AbstractValidator<SwitchCompanyRequest>
{
    public SwitchCompanyRequestValidator()
    {
        RuleFor(x => x.CompanyId)
            .NotEmpty()
            .WithMessage("Firma je povinná.");
    }
}

public sealed class UpdateNotificationPreferencesRequestValidator
    : AbstractValidator<UpdateNotificationPreferencesRequest>
{
    public UpdateNotificationPreferencesRequestValidator()
    {
        RuleFor(x => x.WithinDays)
            .InclusiveBetween(0, 90)
            .WithMessage("WithinDays musí byť 0–90.")
            .When(x => x.WithinDays.HasValue);

        RuleFor(x => x.QuietHoursStartUtc)
            .InclusiveBetween(0, 23)
            .WithMessage("Začiatok quiet hours musí byť 0–23 (UTC).")
            .When(x => x.QuietHoursStartUtc.HasValue);

        RuleFor(x => x.QuietHoursEndUtc)
            .InclusiveBetween(0, 23)
            .WithMessage("Koniec quiet hours musí byť 0–23 (UTC).")
            .When(x => x.QuietHoursEndUtc.HasValue);
    }
}

public sealed class AdminRaUpdateUserRequestValidator : AbstractValidator<AdminRaUpdateUserRequest>
{
    public AdminRaUpdateUserRequestValidator()
    {
        RuleFor(x => x.Email)
            .EmailAddress()
            .WithMessage("Neplatný e-mail.")
            .MaximumLength(200)
            .When(x => x.Email is not null);

        RuleFor(x => x.FirstName)
            .MaximumLength(100)
            .When(x => x.FirstName is not null);

        RuleFor(x => x.LastName)
            .MaximumLength(100)
            .When(x => x.LastName is not null);

        RuleFor(x => x)
            .Must(x => x.Email is not null || x.FirstName is not null || x.LastName is not null)
            .WithMessage("Aspoň jedno pole musí byť vyplnené.");
    }
}

public sealed class AdminRaUpdateCompanyRequestValidator : AbstractValidator<AdminRaUpdateCompanyRequest>
{
    public AdminRaUpdateCompanyRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n))
            .WithMessage("Názov firmy je povinný.")
            .MaximumLength(200)
            .When(x => x.Name is not null);

        RuleFor(x => x.Email)
            .EmailAddress()
            .WithMessage("Neplatný e-mail.")
            .MaximumLength(200)
            .When(x => !string.IsNullOrWhiteSpace(x.Email));

        RuleFor(x => x.City)
            .MaximumLength(100)
            .When(x => x.City is not null);

        RuleFor(x => x.Country)
            .Must(SlovakValidators.BeValidCountryCode)
            .WithMessage("Krajina musí byť 2-písmenový ISO kód.")
            .When(x => x.Country is not null);

        RuleFor(x => x.IcDph)
            .Must(SlovakValidators.BeValidIcDph)
            .WithMessage("IČ DPH musí mať formát SK + 10 číslic.")
            .When(x => x.IcDph is not null);

        RuleFor(x => x.IcDph)
            .NotEmpty()
            .WithMessage("IČ DPH je povinné pri platcovi DPH.")
            .When(x => x.IsVatPayer == true);
    }
}

public sealed class AdminRaJobSettingsDtoValidator : AbstractValidator<AdminRaJobSettingsDto>
{
    public AdminRaJobSettingsDtoValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithMessage("Id je povinné.");

        RuleFor(x => x.Settings)
            .NotNull()
            .WithMessage("Nastavenia jobov sú povinné.")
            .DependentRules(() =>
            {
                RuleFor(x => x.Settings!.OverdueSync)
                    .NotNull()
                    .WithMessage("Overdue sync nastavenia sú povinné.")
                    .SetValidator(new OverdueJobSettingsDtoValidator()!);

                RuleFor(x => x.Settings!.ReminderJob)
                    .NotNull()
                    .WithMessage("Reminder job nastavenia sú povinné.")
                    .SetValidator(new ReminderJobSettingsDtoValidator()!);

                RuleFor(x => x.Settings!.RecurringInvoices)
                    .NotNull()
                    .WithMessage("Recurring invoices nastavenia sú povinné.")
                    .SetValidator(new RecurringJobSettingsDtoValidator()!);
            });
    }
}
