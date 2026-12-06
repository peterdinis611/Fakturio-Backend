using Fakturio.Api.Services.Expenses;

namespace Fakturio.Api.Tests;

public class ExpenseOcrHeuristicTests
{
    [Fact]
    public void Heuristic_extracts_ico_and_total()
    {
        var text = """
            Dodávateľ ABC s.r.o.
            IČO: 12345679
            DIČ: 1234567890
            IČ DPH: SK1234567890
            Dátum: 15.03.2026
            Spolu k úhrade: 123,00 EUR
            """;

        var result = HeuristicExpenseOcrService.ParseHeuristic(text);
        Assert.Equal("heuristic", result.Engine);
        Assert.Equal("12345679", result.SupplierIco);
        Assert.Equal("1234567890", result.SupplierDic);
        Assert.Equal("SK1234567890", result.SupplierIcDph);
        Assert.Equal(new DateOnly(2026, 3, 15), result.IssueDate);
        Assert.Equal(123.00m, result.Total);
        Assert.NotEmpty(result.Lines);
    }
}
