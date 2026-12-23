using static Progress.Api.Analytics.Statistics;

namespace Progress.Api.Analytics;

internal enum WeeklyStatistic { Median, Maximum, Count }

internal static class Trends
{
    public static Insight Weekly(AnalysisData data, string code, string topic, string title, string unit,
        string criteria, int available, Evidence[] series, WeeklyStatistic statistic = WeeklyStatistic.Median)
    {
        var o = data.Options;
        var full = data.Weeks.Where(w => w.Range.Days == 7).Select(w => w.Range.From).ToHashSet();
        var usable = series.Where(p => p.Value.HasValue && full.Contains(AnalysisPeriod.Monday(p.Date))).ToArray();
        var points = usable.GroupBy(p => AnalysisPeriod.Monday(p.Date)).OrderBy(g => g.Key)
            .Select(g => new WeeklyValue(g.Key, g.Count(), statistic switch
            {
                WeeklyStatistic.Maximum => g.Max(p => p.Value!.Value),
                WeeklyStatistic.Count => g.Count(),
                _ => Median(g.Select(p => p.Value!.Value))!.Value
            })).ToArray();
        var ready = usable.Length >= o.TrendSessions && points.Length >= o.TrendWeeks;
        var trend = ready ? TheilSen(points.Select(p => (p.Monday, p.Value)).ToArray()) : null;
        var aggregation = statistic switch
        {
            WeeklyStatistic.Maximum => "máximos",
            WeeklyStatistic.Count => "conteos",
            _ => "medianas"
        };
        return new(code, topic, title, $"{unit}/semana",
            $"Pendiente de Theil-Sen sobre {aggregation} semanales.",
            criteria + " Solo semanas completas de lunes a domingo.",
            [new("sesiones", available, usable.Length, o.TrendSessions),
             new("semanas", data.Weeks.Length, points.Length, o.TrendWeeks)],
            (ready ? usable : series).TakeLast(AnalyticsOptions.EvidenceLimit).ToArray())
        {
            Value = trend?.Value, Sensitivity = trend, WeeklyValues = points,
            Distribution = ready ? Describe(points.Select(p => p.Value), o) : null,
            Result = Clear(trend, o) ? Finding.Observed : Finding.Unclear,
            Limitations = ["Las semanas sin observaciones se omiten y se conserva su distancia temporal."]
        };
    }

    public static bool Clear(Direction? direction, AnalyticsOptions o) =>
        direction is { Stable: true, Value: not 0 } && direction.Agreement >= o.DirectionAgreement;

    public static Insight Compare(AnalysisData data, string code, string topic, string title, string unit,
        string criteria, ActivityRow[] rows, Func<ActivityRow, double?> measure)
    {
        var o = data.Options;
        var earlier = rows.Where(x => data.Period.Previous?.Contains(x.Date) == true).ToArray();
        var later = rows.Where(x => data.Period.Recent?.Contains(x.Date) == true).ToArray();
        var a = earlier.Select(measure).OfType<double>().ToArray();
        var b = later.Select(measure).OfType<double>().ToArray();
        var previous = a.Length >= o.Descriptive ? Describe(a, o) : null;
        var recent = b.Length >= o.Descriptive ? Describe(b, o) : null;
        var diff = recent?.Median - previous?.Median;
        return new(code, topic, title, unit, "Diferencia entre medianas de ventanas de igual duración.",
            criteria, [new("sesiones anteriores", earlier.Length, a.Length, o.PerPeriod),
                       new("sesiones recientes", later.Length, b.Length, o.PerPeriod)],
            earlier.Where(x => measure(x).HasValue).TakeLast(AnalyticsOptions.EvidenceLimit / 2)
                .Concat(later.Where(x => measure(x).HasValue).TakeLast(AnalyticsOptions.EvidenceLimit / 2))
                .Select(x => x.Reference(measure(x))).ToArray())
        {
            TimeCoverage = [TimeCoverage.Of("anterior", earlier.Where(x => measure(x).HasValue).Select(x => x.Date), o),
                TimeCoverage.Of("reciente", later.Where(x => measure(x).HasValue).Select(x => x.Date), o)],
            Value = recent?.Median, Baseline = previous?.Median, Difference = diff,
            ChangePercent = Percent(diff, previous?.Median), Distribution = recent, ReferenceDistribution = previous,
            Result = diff.HasValue && StableContrast(a, b, diff.Value) ? Finding.Observed : Finding.Unclear
        };
    }
}
