using System.Globalization;

namespace Progress.Api.Analytics;

internal sealed record DateRange(DateOnly From, DateOnly To)
{
    public int Days => To.DayNumber - From.DayNumber + 1;
    public bool Contains(DateOnly date) => date >= From && date <= To;
}

internal sealed record AnalysisPeriod(DateOnly AsOf, DateRange Selected, DateRange? Previous,
    DateRange? Recent, DateOnly ContextFrom)
{
    public static DateOnly Today(TimeProvider clock, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);

    public static AnalysisPeriod? Create(string? from, string? to, DateOnly today, AnalyticsOptions options)
    {
        static bool Parse(string? s, out DateOnly date) => DateOnly.TryParseExact(s, "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        var end = today;
        var start = today.AddDays(1 - 7 * options.DefaultWeeks);
        if (from != null || to != null)
        {
            if (!Parse(from, out start) || !Parse(to, out end) || start > end || start > today ||
                end.DayNumber - start.DayNumber >= options.MaxWeeks * 7)
                return null;
            if (end > today) end = today;
        }
        var range = new DateRange(start, end);
        if (range.Days > options.MaxWeeks * 7) return null;
        // Equal exposure including partial weeks. An odd middle day stays in totals only.
        var half = range.Days / 2;
        var lookback = Math.Max(7, 7 * (options.LoadBlocks + 1) - range.Days);
        return new(today, range, half == 0 ? null : new(start, start.AddDays(half - 1)),
            half == 0 ? null : new(end.AddDays(1 - half), end),
            DateOnly.FromDayNumber(Math.Max(0, start.DayNumber - lookback)));
    }

    public static DateOnly Monday(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}
