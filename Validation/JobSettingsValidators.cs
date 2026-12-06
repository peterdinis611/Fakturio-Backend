using FluentValidation;
using Fakturio.Api.Dtos;

namespace Fakturio.Api.Validation;

public sealed class UpdateJobSettingsRequestValidator : AbstractValidator<UpdateJobSettingsRequest>
{
    public UpdateJobSettingsRequestValidator()
    {
        RuleFor(x => x.OverdueSync)
            .NotNull()
            .WithMessage("Overdue sync nastavenia sú povinné.")
            .SetValidator(new OverdueJobSettingsDtoValidator()!);
        RuleFor(x => x.ReminderJob)
            .NotNull()
            .WithMessage("Reminder job nastavenia sú povinné.")
            .SetValidator(new ReminderJobSettingsDtoValidator()!);
        RuleFor(x => x.RecurringInvoices)
            .NotNull()
            .WithMessage("Recurring invoices nastavenia sú povinné.")
            .SetValidator(new RecurringJobSettingsDtoValidator()!);
    }
}

public sealed class OverdueJobSettingsDtoValidator : AbstractValidator<OverdueJobSettingsDto>
{
    public OverdueJobSettingsDtoValidator()
    {
        RuleFor(x => x.RunAtHourUtc)
            .InclusiveBetween(0, 23)
            .WithMessage("Hodina (UTC) musí byť 0–23.");
        RuleFor(x => x.RunAtMinuteUtc)
            .InclusiveBetween(0, 59)
            .WithMessage("Minúta (UTC) musí byť 0–59.");
        RuleFor(x => x.StartupDelaySeconds)
            .InclusiveBetween(0, 3600)
            .WithMessage("Startup delay musí byť 0–3600 s.");
        RuleFor(x => x.DisabledRecheckHours)
            .InclusiveBetween(1, 168)
            .WithMessage("Disabled recheck musí byť 1–168 h.");
    }
}

public sealed class ReminderJobSettingsDtoValidator : AbstractValidator<ReminderJobSettingsDto>
{
    public ReminderJobSettingsDtoValidator()
    {
        RuleFor(x => x.RunAtHourUtc)
            .InclusiveBetween(0, 23)
            .WithMessage("Hodina (UTC) musí byť 0–23.");
        RuleFor(x => x.RunAtMinuteUtc)
            .InclusiveBetween(0, 59)
            .WithMessage("Minúta (UTC) musí byť 0–59.");
        RuleFor(x => x.StartupDelaySeconds)
            .InclusiveBetween(0, 3600)
            .WithMessage("Startup delay musí byť 0–3600 s.");
        RuleFor(x => x.DisabledRecheckHours)
            .InclusiveBetween(1, 168)
            .WithMessage("Disabled recheck musí byť 1–168 h.");
        RuleFor(x => x.WithinDays)
            .InclusiveBetween(0, 90)
            .WithMessage("WithinDays musí byť 0–90.");
        RuleFor(x => x.MinDaysBetweenReminders)
            .InclusiveBetween(0, 365)
            .WithMessage("Min. dní medzi upomienkami musí byť 0–365.");
    }
}

public sealed class RecurringJobSettingsDtoValidator : AbstractValidator<RecurringJobSettingsDto>
{
    public RecurringJobSettingsDtoValidator()
    {
        RuleFor(x => x.IntervalHours)
            .InclusiveBetween(1, 168)
            .WithMessage("Interval musí byť 1–168 h.");
        RuleFor(x => x.StartupDelaySeconds)
            .InclusiveBetween(0, 3600)
            .WithMessage("Startup delay musí byť 0–3600 s.");
        RuleFor(x => x.DisabledRecheckHours)
            .InclusiveBetween(1, 168)
            .WithMessage("Disabled recheck musí byť 1–168 h.");
    }
}
