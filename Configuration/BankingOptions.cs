namespace Fakturio.Api.Configuration;

public sealed class BankingOptions
{
    public const string SectionName = "Banking";

    public Psd2SandboxOptions Psd2Sandbox { get; set; } = new();

    /// <summary>
    /// Generic PSD2 AIS HTTP connector (GoCardless / Salt Edge / bank aggregator REST).
    /// When BaseUrl is set, payment import prefers AIS over the local sandbox.
    /// </summary>
    public Psd2AisOptions Psd2Ais { get; set; } = new();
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

public sealed class Psd2AisOptions
{
    public bool Enabled { get; set; }

    /// <summary>AIS API base URL, e.g. https://bankaccountdata.gocardless.com/api/v2/</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Bearer / secret token for the AIS provider.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Account / requisition id used in the transactions path.</summary>
    public string? AccountId { get; set; }

    /// <summary>
    /// Relative path template. Placeholders: {accountId}, {from}, {to}.
    /// Default matches a common GoCardless-style account transactions endpoint.
    /// </summary>
    public string TransactionsPath { get; set; } =
        "accounts/{accountId}/transactions/?date_from={from}&date_to={to}";

    public int TimeoutSeconds { get; set; } = 45;
}
