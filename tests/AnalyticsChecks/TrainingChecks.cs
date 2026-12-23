using Progress.Api.Analytics;
using Progress.Api.Models;

internal static class TrainingChecks
{
    public static void Run(Action<bool, string> check, DateOnly today)
    {
        var options = new AnalyticsOptions();
        var period = AnalysisPeriod.Create(null, null, today, options)!;
        ActivityRow Row(int ago, int? rpe = 4) => new()
        {
            Id = Guid.NewGuid(), Date = today.AddDays(-ago), DurationSeconds = 1800, Rpe = rpe,
            DistanceKm = 5, Pace = 360, HeartRate = 150, TrainingLoad = 0
        };
        AnalysisData Data(params ActivityRow[] rows) => new(period, options, rows, default);
        var empty = Data(Row(-1), Row(100));
        check(TrainingMetrics.Calculate(empty).All.DaysSinceLast == null && empty.Selected.Length == 0 &&
              empty.Insights.All(x => x.Status == Finding.Insufficient), "empty and future");
        var first = Data(Row(0, null));
        var one = TrainingMetrics.Calculate(first);
        check(one.All.ActiveDays == 1 && one.LoadBlocks[0].Totals is
            { PerceivedLoad: null, WithRpe: 0, GarminLoad: 0, WithGarmin: 1 } &&
            first.Insights.First(x => x.Code == "volume.duration") is
            { Evidence: [{ Value: 30 }], Samples: [{ Valid: 1, Missing: 2 }], Value: null }, "useful first session");
        var data = Data(Row(1), Row(2, null), Row(1), Row(7), Row(14), Row(21), Row(28),
            Row(15) with { Type = ActivityType.Strength, TrainingLoad = null, DistanceKm = null });
        var result = TrainingMetrics.Calculate(data);
        check(result.All.ActiveDays == 7 && result.All.LongestStreak == 2 &&
              result.Running.ActiveDays == 6 && result.All.RecordedWeeks == 5 && result.All.CalendarWeeks == 12,
              "streaks, calendar and same day");
        check(data.Insights.Single(x => x.Code == "load.rpe") is
            { Value: 240, Baseline: 120, Difference: 120, ChangePercent: 100, Status: Finding.Observed } &&
            data.Insights.Single(x => x.Code == "load.garmin") is { Value: 0, ChangePercent: null },
            "independent loads, median and percent");
        check(data.Coverage.Single(x => x.Field == "rpe") is { Valid: 7, Total: 8 } &&
              data.Coverage.Single(x => x.Field == "garminLoad") is { Valid: 7, Total: 7 }, "denominators");
        foreach (var count in new[] { 2, 3, 4 })
        {
            var test = Data(Enumerable.Range(0, count).SelectMany(i => new[] { Row(21 * i + 21), Row(21 * i + 15),
                Row(21 * i + 7) with { Pace = 355 } }).ToArray());
            var analysis = TrainingMetrics.Calculate(test);
            var gap = test.Insights.Single(x => x.Code == "gap.all");
            check(gap.Samples[0].Valid == count && (gap.Status == Finding.Observed) == (count >= options.Episodes)
                  && analysis.Running.Gaps.Last() is { PaceChange: -5, DaysWithoutRecord: 7, MedianRpe: 4 },
                  "independent episodes and matched return");
        }
        var overlap = TrainingMetrics.Calculate(Data(Row(35), Row(29), Row(21), Row(13), Row(1)));
        check(overlap.All.Gaps.Count(g => g.Independent) == 1 && !overlap.All.Gaps.Last().Independent,
            "overlap and insufficient follow-up");
        check(overlap.All.Gaps.Any(x => x.Exclusion == "Se solapa con otro episodio.") &&
              overlap.All.Gaps.Last().Exclusion == "Seguimiento incompleto.", "explicit episode exclusions");
        var longRange = AnalysisPeriod.Create("2025-07-01", "2026-01-04", today, options)!;
        foreach (var n in new[] { 5, 6, 7 })
        {
            var rows = Enumerable.Range(0, n).SelectMany(i => new[] { Row(21 * i + 21),
                Row(21 * i + 15), Row(21 * i + 7) with { Pace = 370 } });
            var test = new AnalysisData(longRange, options, rows, default);
            TrainingMetrics.Calculate(test);
            var returns = test.Insights.Single(x => x.Code == "gap.return");
            check(returns.Samples[0].Valid == n && returns.Difference == 10 &&
                  (returns.Status == Finding.Observed) == (n >= options.Pairs),
                  "independent pairs of comparable returns");
        }
        var ambiguous = Data(Row(21), Row(15), Row(7), Row(7));
        check(TrainingMetrics.Calculate(ambiguous).Running.Gaps.Last() is { Independent: true, PaceChange: null }
              && ambiguous.Insights.Single(x => x.Code == "gap.return").Samples[0].Excluded == 1,
              "multiple sessions on return date");
        var narrow = AnalysisPeriod.Create("2026-01-04", "2026-01-04", today, options)!;
        check(AnalysisEngine.Calculate(new(narrow, options, [Row(1)], default)).Highlights.Length == 0,
              "context alone cannot populate an empty selection");
        foreach (var count in new[] { 2, 3, 4 })
        {
            var test = Data(Enumerable.Range(0, count).Select(i => Row(i)).ToArray());
            TrainingMetrics.Calculate(test);
            check((test.Insights.Single(x => x.Code == "volume.duration").Value != null) == (count >= 3),
                "descriptive minimum");
        }
    }
}
