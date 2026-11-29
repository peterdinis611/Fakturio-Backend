namespace Fakturio.Api.Configuration;

public sealed class PeppolOptions
{
    public const string SectionName = "Peppol";

    /// <summary>
    /// When true, POST /api/integrations/peppol/send accepts a sandbox enqueue (202)
    /// instead of 501. Does not perform real AS4 delivery.
    /// </summary>
    public bool SandboxSendEnabled { get; set; }
}
