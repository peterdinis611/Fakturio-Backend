namespace Fakturio.Api.Services.Company;

public static class AccountingPeriod
{
    public static bool IsClosed(DateOnly? lockedThrough, DateOnly date) =>
        lockedThrough is { } through && date <= through;

    public static bool IsMonthEnd(DateOnly date)
    {
        var last = DateTime.DaysInMonth(date.Year, date.Month);
        return date.Day == last;
    }
}
