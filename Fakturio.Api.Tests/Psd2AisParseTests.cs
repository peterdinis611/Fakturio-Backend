using System.Text.Json;
using Fakturio.Api.Services.Payments;

namespace Fakturio.Api.Tests;

public class Psd2AisParseTests
{
    [Fact]
    public void Parses_gocardless_style_booked_credits()
    {
        const string json = """
            {
              "transactions": {
                "booked": [
                  {
                    "bookingDate": "2026-02-10",
                    "transactionAmount": { "amount": "150.00", "currency": "EUR" },
                    "remittanceInformationUnstructured": "VS 2026001",
                    "debtorName": "Klient s.r.o.",
                    "endToEndId": "2026001"
                  },
                  {
                    "bookingDate": "2026-02-11",
                    "transactionAmount": { "amount": "-20.00", "currency": "EUR" },
                    "remittanceInformationUnstructured": "fee"
                  }
                ]
              }
            }
            """;

        using var doc = JsonDocument.Parse(json);
        var rows = Psd2AisPaymentImport.ParseTransactions(doc.RootElement);
        Assert.Single(rows);
        Assert.Equal(150.00m, rows[0].Amount!.Value);
        Assert.Equal("2026001", rows[0].RawVs);
        Assert.Equal("Klient s.r.o.", rows[0].Counterparty);
    }
}
