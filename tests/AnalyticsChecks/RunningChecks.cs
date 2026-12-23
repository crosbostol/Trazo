using Progress.Api.Analytics;

internal static class RunningChecks
{
    public static void Run(Action<bool, string> check, DateOnly today)
    {
        var o = new AnalyticsOptions();
        var range = AnalysisPeriod.Create(null, null, today, o)!;
        ActivityRow Run(int day, double pace = 360, int heart = 150) => new()
        {
            Id = Guid.NewGuid(), Date = today.AddDays(-day), DistanceKm = 5,
            DurationSeconds = (int)(5 * pace), Pace = pace, HeartRate = heart,
            Ascent = 25, RunningSeconds = 1500, WalkingSeconds = 180, MovingSeconds = 1720,
            Rpe = 4, Stride = 1, Power = 170, Cadence = 160
        };
        AnalysisData Data(params ActivityRow[] rows) => new(range, o, rows, default);
        var first = Run(0);
        var endurance = RunningMetrics.Calculate(Data(first));
        check(endurance is { RunningSeconds: 1500, WithWalking: 1, UnclassifiedSeconds: 120, StoppedSeconds: 80 } &&
              Math.Abs(endurance.PercentOfClassified!.Value - 150000d / 1680) < 1e-8 &&
              Math.Abs(endurance.PercentOfTotal!.Value - 150000d / 1800) < 1e-8, "time denominators, pauses and walking");
        check(first.Efficiency(o) == 60000d / 360 / 150 && (first with { TotalSeconds = 1799 }).Efficiency(o) == null
              && (first with { Pace = 200 }).Efficiency(o) == null, "aligned average pace and heart rate");
        var goals = RunningMetrics.Calculate(Data(Run(0) with { DistanceKm = 42.195 },
            Run(1) with { DistanceKm = 21.0975, WalkingSeconds = null }, Run(2) with { DistanceKm = 14.999 }));
        check(goals.Milestones.Select(x => x.Count).SequenceEqual([3, 2, 2, 1]) &&
              goals.Milestones[2] is { WithWalking: 1, UnknownWalking: 1 } && goals.Milestones[0].Latest?.Date == today,
              "goals, walking and date");
        foreach (var n in new[] { 5, 6, 7 })
        {
            var data = Data(Enumerable.Range(0, n).SelectMany(i => new[] { Run(42 + i * 6), Run(i * 6, 350, 145) }).ToArray());
            RunningMetrics.Calculate(data);
            var comparison = data.Insights.Single(x => x.Code == "run.pace");
            check(comparison.Samples.Single().Valid == n && comparison.Difference == -10 &&
                (comparison.Status == Finding.Favorable) == (n >= o.Pairs) &&
                comparison.Evidence.Select(x => x.ComparedWith).Distinct().Count() == n,
                "paired pace and no reuse");
            check((data.Insights.Single(x => x.Code == "run.heartRate").Status == Finding.Favorable) == (n >= o.Pairs)
               && (data.Insights.Single(x => x.Code == "run.distance").Status == Finding.Unclear) == (n >= o.PerPeriod),
               "paired heart rate and periods");
            check((data.Insights.Single(x => x.Code == "run.cadence").Status == Finding.Unclear) == (n >= o.Pairs),
                "technique direction");
            var trend = Data(Enumerable.Range(0, n).Select(i => Run(i / 2 * 7) with { DistanceKm = 12 - i / 4d }).ToArray());
            RunningMetrics.Calculate(trend);
            check((trend.Insights.Single(x => x.Code == "run.long").Status == Finding.Observed) == (n >= o.TrendSessions),
                "weekly long runs");
        }
        foreach (var n in new[] { 2, 3, 4 })
        {
            var grouped = Data(Enumerable.Range(0, 8).Select(i => Run(i % n * 7)).ToArray());
            RunningMetrics.Calculate(grouped);
            check(grouped.Insights.Single(x => x.Code == "run.efficiency").Samples[1].Missing == Math.Max(0, 3 - n),
                "weekly distribution");
        }
        foreach (var x in new[] { first with { DistanceKm = 9 }, first with { Ascent = 51 },
                     first with { Rpe = 7 }, first with { DurationSeconds = 2400 }, first with { RunningSeconds = 100 },
                     first with { HeartRate = 156 }, first with { Pace = 0 }, first with { DistanceKm = null } })
        {
            var test = Data(Run(43), x);
            RunningMetrics.Calculate(test);
            check(test.Insights.Single(x => x.Code == "run.pace") is { Samples: [{ Valid: 0 }], Blocker: not null },
                "ineligible run");
        }
        var concentrated = Data(Enumerable.Range(0, 6)
            .SelectMany(i => new[] { Run(43), Run(0, 350, 145) }).ToArray());
        RunningMetrics.Calculate(concentrated);
        var sameDay = concentrated.Insights.Single(x => x.Code == "run.pace");
        check(sameDay is { Status: Finding.Insufficient, Samples: [{ Missing: 0 }], Difference: -10,
                TimeCoverage: [{ Days: 1, MissingDays: 1 }, { Days: 1, MissingDays: 1 }] } &&
              sameDay.Interpretation.Contains("pocos días"), "six pairs on two dates are descriptive only");
        var partial = new AnalysisData(AnalysisPeriod.Create("2025-12-23", "2026-01-04", today, o)!,
            o, [Run(10), Run(6), Run(3)], default);
        RunningMetrics.Calculate(partial);
        check(partial.Insights.Single(x => x.Code == "run.efficiency") is
              { WeeklyValues: [{ Sessions: 2 }], Samples: [{ Valid: 2, Excluded: 1 }, { Valid: 1 }] },
              "partial week in totals only");
        var outlier = Data(Enumerable.Range(0, 7)
            .SelectMany(i => new[] { Run(43 + i), Run(i, i == 0 ? 400 : 350) }).ToArray());
        RunningMetrics.Calculate(outlier);
        check(outlier.Insights.Single(x => x.Code == "run.pace") is
            { Status: Finding.Favorable, Distribution.Outliers: 1, Evidence: [{ Outlier: true, Value: 400 }, ..] },
            "reported extreme preserves original and stable direction");
        var relaxed = new AnalysisData(range, o with { HeartTolerance = 6 }, [Run(43), Run(1, 351, 156), Run(0)], default);
        RunningMetrics.Calculate(relaxed);
        check(relaxed.Insights.Single(x => x.Code == "run.pace").Samples[0].Valid == 1 &&
              relaxed.Insights.Single(x => x.Code == "run.pace").Evidence[0].Date == today.AddDays(-1),
              "configurable tolerance with one matching session");
    }
}
