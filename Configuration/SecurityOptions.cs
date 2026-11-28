namespace Fakturio.Api.Configuration;

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>
    /// When true in Production, skip Email/Turnstile startup fail-fast
    /// (local docker / staging only — never leave on for a public deploy).
    /// </summary>
    public bool AllowInsecureProductionDefaults { get; set; }
}
