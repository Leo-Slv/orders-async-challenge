using OrderFlow.Core.Modules.Orders.Contracts;

namespace OrderFlow.Core.Modules.Assistant.Application;

/// <summary>The names are part of the HTTP contract and of what the model may ask for.</summary>
public enum Period
{
    Today,
    ThisMonth,
    AllTime,
}

internal static class PeriodExtensions
{
    private static readonly TimeZoneInfo BusinessZone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>The days and months are those of the business time zone, whatever that of the server.</summary>
    public static InstantRange ToRange(this Period period, DateTimeOffset now)
    {
        var today = TimeZoneInfo.ConvertTime(now, BusinessZone).Date;
        var month = new DateTime(today.Year, today.Month, 1);

        return period switch
        {
            Period.Today => Between(today, today.AddDays(1)),
            Period.ThisMonth => Between(month, month.AddMonths(1)),
            Period.AllTime => new InstantRange(null, null),
            _ => throw new ArgumentOutOfRangeException(nameof(period)),
        };
    }

    private static InstantRange Between(DateTime start, DateTime end) => new(ToUtc(start), ToUtc(end));

    private static DateTimeOffset ToUtc(DateTime local) => new(TimeZoneInfo.ConvertTimeToUtc(local, BusinessZone));
}
