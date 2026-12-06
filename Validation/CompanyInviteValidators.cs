using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using FluentValidation;

namespace Fakturio.Api.Validation;

public sealed class CreateCompanyInviteRequestValidator : AbstractValidator<CreateCompanyInviteRequest>
{
    public CreateCompanyInviteRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().EmailAddress();

        RuleFor(x => x.Role)
            .Must(role =>
                string.IsNullOrWhiteSpace(role)
                || role == CompanyRoles.Admin
                || role == CompanyRoles.Member)
            .WithMessage("Rola musí byť Admin alebo Member.");
    }
}

public sealed class AcceptCompanyInviteRequestValidator : AbstractValidator<AcceptCompanyInviteRequest>
{
    public AcceptCompanyInviteRequestValidator()
    {
        RuleFor(x => x.Token)
            .NotEmpty();
    }
}
