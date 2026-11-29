namespace Fakturio.Api.Configuration;

public sealed class BankingOptions
{
    public const string SectionName = "Banking";

    public Psd2SandboxOptions Psd2Sandbox { get; set; } = new();
}

public sealed class Psd2SandboxOptions
{
    public bool Enabled { get; set; }

    /// <summary>
    /// When true (and <see cref="Enabled"/>), returns synthetic credit rows for import testing.
    /// When false, the connector responds with HTTP 501 so clients never treat an empty list as “no payments”.
    /// </summary>
    public bool SimulateTransactions { get; set; }
}