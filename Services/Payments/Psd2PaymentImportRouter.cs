using Fakturio.Api.Configuration;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Services.Common;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Payments;

/// <summary>
/// Prefers configured PSD2 AIS HTTP connector; falls back to local sandbox.
/// </summary>
public sealed class Psd2PaymentImportRouter(
    Psd2AisPaymentImport ais,
    Psd2SandboxPaymentImport sandbox,
    IOptions<BankingOptions> options) : IBankPaymentImport
{
    public string ProviderKey =>
        options.Value.Psd2Ais.Enabled && !string.IsNullOrWhiteSpace(options.Value.Psd2Ais.BaseUrl)
            ? ais.ProviderKey
            : sandbox.ProviderKey;

    public Task<ServiceResult<IReadOnlyList<PaymentImportSourceRow>>> FetchTransactionsAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        if (options.Value.Psd2Ais.Enabled && !string.IsNullOrWhiteSpace(options.Value.Psd2Ais.BaseUrl))
            return ais.FetchTransactionsAsync(from, to, ct);

        return sandbox.FetchTransactionsAsync(from, to, ct);
    }
}
