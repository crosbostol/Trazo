using Progress.Api.Analytics;
using static Progress.Api.Analytics.Statistics;

internal static class StatisticsChecks
{
    public static void Run(Action<bool, string> check, DateOnly today)
    {
        var o = new AnalyticsOptions();
        check(o.IsValid() && !(o with { DirectionAgreement = .5 }).IsValid(), "options validation");
        foreach (var minimum in new[] { o.Individual, o.Descriptive, o.TrendSessions, o.TrendWeeks,
                     o.PerPeriod, o.Pairs, o.Correlation, o.PerGroup, o.Episodes })
        foreach (var valid in new[] { minimum - 1, minimum, minimum + 1 })
        {
            var sample = new Sample("sesiones", valid + 3, valid, minimum);
            check(sample.Missing == (valid < minimum ? 1 : 0) && sample.Excluded == 3, "minimum boundary");
        }

        var range = AnalysisPeriod.Create(null, null, today, o)!;
        check(range.Selected.Days == 84 && range.Recent!.Days == 42 && range.Previous!.Days == 42 &&
              range.Previous.To.AddDays(1) == range.Recent.From, "12 weeks and equal windows");
        check(AnalysisPeriod.Create("2026-01-01", "2026-01-09", today, o)?.Selected.To == today &&
              AnalysisPeriod.Create("2026-01-01", "2026-01-03", today, o) is
                  { Recent.Days: 1, Previous.Days: 1 }, "future cutoff and odd interval");
        check(AnalysisPeriod.Create("2026-01-01", null, today, o) == null &&
              AnalysisPeriod.Create("2026-01-05", "2026-01-06", today, o) == null &&
              AnalysisPeriod.Create("2025-01-01", "2026-01-04", today, o) == null &&
              AnalysisPeriod.Create("2025-01-06", "2026-01-04", today, o)?.Selected.Days == 364,
            "missing dates, entirely future and 52 weeks");
        check(AnalysisPeriod.Monday(new(2026, 1, 1)) == new DateOnly(2025, 12, 29), "Monday across New Year");
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Santiago");
        check(AnalysisPeriod.Today(new Clock(new(2026, 1, 1, 2, 59, 0, TimeSpan.Zero)), zone) == new DateOnly(2025, 12, 31)
           && AnalysisPeriod.Today(new Clock(new(2026, 1, 1, 3, 0, 0, TimeSpan.Zero)), zone) == new DateOnly(2026, 1, 1)
           && AnalysisPeriod.Today(new Clock(new(2026, 7, 1, 3, 30, 0, TimeSpan.Zero)), zone) == new DateOnly(2026, 6, 30),
           "Santiago summer and winter");
        check(Describe([1, 2, 3, 4, 99], o) is { Median: 3, Q1: 2, Q3: 4, Iqr: 2, Mad: 1, Outliers: 1 } &&
              Describe([], o) == null && Median([1, 4]) == 2.5, "quartiles, MAD and extremes");
        check(Spearman([(1, 4), (2, 3), (2, 1)]) is double r && Math.Abs(r + Math.Sqrt(.75)) < 1e-9 &&
              Spearman([(1, 2), (1, 1)]) == null && Spearman([]) == null, "ties and zero variance");
        check(Differences([-4, 1, 2]) is { Stable: false } && Differences([3, 4, 5]) is { Stable: true } &&
              !StableContrast([0, 2], [1, 3], 1), "sensitivity");
        check(TheilSen([(today, 5), (today.AddDays(7), 7), (today.AddDays(28), 13)]) is
            { Stable: true, Value: 2, Agreement: 1 }, "slope with gaps");
        check(Bounds([1, 9]) == (1d, 9d) && Bounds([5, 1, 3]) == (2d, 4d) &&
              Bounds([0, 1, 8, 9]) == (1d, 8d), "leave-one-out extrema for even and odd samples");
        // Independent reference: rebuild all pairs for each omission, including tied slopes and gaps.
        foreach (var length in new[] { 2, 3, 4, 11, 24, 52 })
        foreach (var mode in new[] { "flat", "increasing", "irregular" })
        {
            var points = Enumerable.Range(0, length).Select(i => (
                Week: today.AddDays(7 * (i + (i > 3 ? 2 : 0))),
                Value: mode == "flat" ? 1d : mode == "increasing" ? i : i * 17 % 13)).ToArray();
            double[] Slopes(int omit) => (from a in Enumerable.Range(0, length)
                from b in Enumerable.Range(a + 1, length - a - 1)
                where a != omit && b != omit
                select (points[b].Value - points[a].Value) /
                    (points[b].Week.DayNumber - points[a].Week.DayNumber) * 7).ToArray();
            var all = Slopes(-1);
            var value = Median(all)!.Value;
            var sign = Math.Sign(value);
            var stable = Enumerable.Range(0, length).All(i =>
                Median(Slopes(i)) is double m && Math.Sign(m) == sign);
            var agreement = all.Count(x => Math.Sign(x) == sign) / (double)all.Length;
            check(TheilSen(points) == new Direction(value, agreement, stable), $"weekly sensitivity {mode}/{length}");
        }
        check(Sum([null]) == null && Sum([null, 0]) == 0 && Sum([double.MaxValue, double.MaxValue]) == null &&
              Percent(1, 0) == null && Percent(2, 4) == 50, "missing and overflow");
    }

    internal sealed class Clock(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }
}
