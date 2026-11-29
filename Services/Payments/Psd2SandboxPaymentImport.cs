using Fakturio.Api.Common;
using Fakturio.Api.Configuration;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Services.Common;
using Microsoft.Extensions.Options;

namespace Fakturio.Api.Services.Payments;

/// <summary>
/// PSD2 sandbox placeholder — not a real bank connector.
/// Returns HTTP 501 when enabled without simulation so clients never treat an empty list as “no payments”.
/// Optional <see cref="Psd2SandboxOptions.SimulateTransactions"/> yields synthetic credits for contract tests.
/// </summary>
public sealed class Psd2SandboxPaymentImport(IOptions<BankingOptions> options) : IBankPaymentImport
{
    public string ProviderKey => "psd2-sandbox";

    public Task<ServiceResult<IReadOnlyList<PaymentImportSourceRow>>> FetchTransactionsAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        if (!options.Value.Psd2Sandbox.Enabled)
        {
            return Task.FromResult(ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.BadRequest(
                "PSD2 sandbox import is not enabled. Use CSV or FIO.",
                ErrorCodes.BadRequest));
        }

        if (options.Value.Psd2Sandbox.SimulateTransactions)
        {
            if (to < from)
            {
                return Task.FromResult(ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.BadRequest(
                    "Invalid date range.",
                    ErrorCodes.BadRequest));
            }

            var mid = from.AddDays(Math.Max(0, (to.DayNumber - from.DayNumber) / 2));
            IReadOnlyList<PaymentImportSourceRow> rows =
            [
                new PaymentImportSourceRow(
                    1,
                    "PSD2SIM001",
                    123.00m,
                    mid.ToString("yyyy-MM-dd"),
                    "PSD2 Sandbox Payer",
                    "Simulated PSD2 credit",
                    "EUR"),
            ];

            return Task.FromResult(ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.Ok(rows));
        }

        return Task.FromResult(ServiceResult<IReadOnlyList<PaymentImportSourceRow>>.Fail(
            "PSD2 sandbox import is not implemented yet. Use CSV or FIO, or enable Banking:Psd2Sandbox:SimulateTransactions for synthetic rows.",
            StatusCodes.Status501NotImplemented,
            ErrorCodes.NotImplemented));
    }
}
