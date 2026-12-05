namespace Fakturio.Api.Services.Payments;

/// <summary>
/// Rates are foreign-currency units per 1 EUR (ECB style). EUR amount = foreign / rate.
/// Positive result is a gain (fewer units per EUR at payment than at issue).
/// </summary>
public static class FxDifference
{
    public static decimal? InEur(decimal foreignAmount, decimal? unitsPerEurAtIssue, decimal? unitsPerEurAtPayment)
    {
        if (unitsPerEurAtIssue is not > 0 || unitsPerEurAtPayment is not > 0)
            return null;

        var atIssue = foreignAmount / unitsPerEurAtIssue.Value;
        var atPayment = foreignAmount / unitsPerEurAtPayment.Value;
        return Math.Round(atPayment - atIssue, 2, MidpointRounding.AwayFromZero);
    }
}
