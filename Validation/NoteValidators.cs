using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using FluentValidation;

namespace Fakturio.Api.Validation;

public sealed class CreateNoteRequestValidator : AbstractValidator<CreateNoteRequest>
{
    public CreateNoteRequestValidator()
    {
        RuleFor(x => x.Title)
            .Must(t => !string.IsNullOrWhiteSpace(t))
            .WithMessage("Názov je povinný.")
            .MaximumLength(200)
            .WithMessage("Názov môže mať najviac 200 znakov.");
        RuleFor(x => x.Body)
            .MaximumLength(16000)
            .WithMessage("Text môže mať najviac 16 000 znakov.");
        RuleFor(x => x.BodyFormat)
            .Must(v => v is null || NoteBodyFormats.IsKnown(v))
            .WithMessage("Neplatný formát poznámky (html alebo markdown).");
    }
}

public sealed class UpdateNoteRequestValidator : AbstractValidator<UpdateNoteRequest>
{
    public UpdateNoteRequestValidator()
    {
        RuleFor(x => x.Title)
            .Must(t => !string.IsNullOrWhiteSpace(t))
            .WithMessage("Názov je povinný.")
            .MaximumLength(200)
            .WithMessage("Názov môže mať najviac 200 znakov.")
            .When(x => x.Title is not null);
        RuleFor(x => x.Body)
            .MaximumLength(16000)
            .WithMessage("Text môže mať najviac 16 000 znakov.")
            .When(x => x.Body is not null);
        RuleFor(x => x.BodyFormat)
            .Must(v => v is null || NoteBodyFormats.IsKnown(v))
            .WithMessage("Neplatný formát poznámky (html alebo markdown).");
    }
}
