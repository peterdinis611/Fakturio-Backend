namespace Fakturio.Api.Configuration;

public sealed class PeppolOptions
{
    public const string SectionName = "Peppol";

    /// <summary>
    /// When true, POST /api/integrations/peppol/send accepts a sandbox enqueue (202)
    /// instead of 501. Does not perform real AS4 delivery.
    /// </summary>
    public bool SandboxSendEnabled { get; set; }

    /// <summary>
    /// HTTP access-point base URL (Storecove / Oxalis REST / custom AP gateway).
    /// When set, send posts UBL 2.1 to {AccessPointBaseUrl}/{SendPath} with optional ApiKey.
    /// </summary>
    public string? AccessPointBaseUrl { get; set; }

    /// <summary>Bearer / API key for the access point (sent as Authorization: Bearer …).</summary>
    public string? ApiKey { get; set; }

    /// <summary>Relative path appended to AccessPointBaseUrl (default: send).</summary>
    public string SendPath { get; set; } = "send";

    /// <summary>HTTP timeout for access-point calls.</summary>
    public int TimeoutSeconds { get; set; } = 60;
}
