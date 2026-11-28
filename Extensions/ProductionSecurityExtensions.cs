using Fakturio.Api.Configuration;

namespace Fakturio.Api.Extensions;

public static class ProductionSecurityExtensions
{
    public static void ValidateProductionSecurity(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        if (!environment.IsProduction())
            return;

        var security = configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>()
            ?? new SecurityOptions();
        if (security.AllowInsecureProductionDefaults)
            return;

        var email = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()
            ?? new EmailOptions();
        var provider = email.Provider?.Trim() ?? "None";
        if (string.Equals(provider, "None", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(provider)
            || !email.IsConfigured)
        {
            throw new InvalidOperationException(
                "Production requires Email:Provider Smtp or Resend (with FromAddress + credentials). "
                + "Set Security:AllowInsecureProductionDefaults=true only for local docker.");
        }

        if (string.Equals(provider, "Virtual", StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "Log", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Production rejects Email:Provider Virtual/Log. Use Smtp or Resend.");
        }

        var turnstile = configuration.GetSection(TurnstileOptions.SectionName).Get<TurnstileOptions>()
            ?? new TurnstileOptions();
        if (!turnstile.Enabled
            || string.IsNullOrWhiteSpace(turnstile.Secret)
            || string.IsNullOrWhiteSpace(turnstile.SiteKey))
        {
            throw new InvalidOperationException(
                "Production requires Turnstile:Enabled=true with Secret and SiteKey. "
                + "Set Security:AllowInsecureProductionDefaults=true only for local docker.");
        }
    }
}
