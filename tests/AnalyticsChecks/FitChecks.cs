using Progress.Api.Analytics;
using Progress.Api.Models;

internal static class FitChecks
{
    internal static FitSeries Example(bool intervals = false)
    {
        var seconds = Enumerable.Range(0, 1201).ToArray();
        int?[] Column(Func<int, int> f) => seconds.Select(i => (int?)f(i)).ToArray();
        var bpm = Column(t => t < 600 ? 140 : 146);
        var laps = intervals ? Enumerable.Range(1, 5).Select(i => new FitLap(i * 180, i * 180 + 60,
            60000, new[] { 23500, 23000, 22900, 23300, 23900 }[i-1], 150, 170, 270, 1, "active")).ToArray() : [];
        foreach (var l in laps) bpm[l.End] = 170;
        return new(1, 1200000, 1200, seconds, Column(t => t * 250), Column(_ => 2500), Column(_ => 5400),
            bpm, Column(_ => 20000), Column(_ => 200), Column(_ => 0),
            [new(0, 1200, "run", 1200000)], laps, [],
            new([102, 122, 142, 162, 183], [60000, 410000, 590000, 120000, 0], 20000), null);
    }

    internal static void Run(Action<bool,string> check, DateOnly today)
    {
        FitMetrics Read(FitSeries s)
        {
            s.Validate();
            return FitMetrics.Calculate(s);
        }
        var steady = Example();
        var m = Read(steady);
        check(m is { Version: 1, LongestSeconds: 1200, Drift: { First: 140, Second: 146, Seconds: 1200 } },
            "continuous run and paired drift halves");
        check(Read(steady with { PauseEdges = [590, 620] }) is { LongestSeconds: 590, Drift: null },
            "no joining across pauses");
        check(Read(steady with { Segments = [] }).LongestSeconds == null, "no movement classification");
        check(Read(steady with { Segments = [new(0, 500, "run", null), new(500, 620, "walk", null),
            new(620, 1200, "run", null)] }).LongestSeconds == 580, "walking splits runs");
        var hills = Example();
        hills.AltitudeDm[659] += 60;
        check(Read(hills).Drift == null, "different gradients");
        var pace = Example();
        Array.Fill(pace.SpeedMmS, (int?)2700, 600, 600);
        check(Read(pace).Drift == null, "different speeds");
        var workout = Example(true);
        var w = Read(workout);
        check(w.Drift == null && w.Efforts.Select(x => x.Drop).SequenceEqual([30,30,24,24,24]),
            "individual effort recovery, no drift across efforts");
        check(w.Regularity is { EqualTime: true, SpreadPercent: 4.29 } && w.Regularity.Numbers.Length == 5,
            "five comparable distances");
        var timed = Read(workout with { Laps = [new(0, 50, 50000, 20000, null, null, null, null, "interval"),
            new(100, 160, 60000, 20100, null, null, null, null, "interval")] });
        check(timed.Regularity is { EqualTime: false, SpreadPercent: 18.18 } && timed.Efforts[0].Drop == null,
            "equal distances, next effort interrupts recovery");
        check(Read(workout with { PauseEdges = [280, 290] }).Efforts[0].Drop == null, "paused recovery");
        workout.Bpm[280] = null;
        check(Read(workout).Efforts[0].Drop == null, "no filling pulse gaps");
        workout.Bpm[280] = 140;
        workout.Bpm[300] = 175;
        check(Read(workout).Efforts[0].Drop == -5, "preserve signed recovery");
        var gap = Example(true);
        // Remove a whole timestamp, not just its pulse.
        var sparse = gap with {
            Seconds = [..gap.Seconds.Take(280), ..gap.Seconds.Skip(281)], DistanceCm = gap.DistanceCm[1..],
            AltitudeDm = gap.AltitudeDm[1..], SpeedMmS = gap.SpeedMmS[1..], Bpm = gap.Bpm[1..],
            Watts = gap.Watts[1..], Field90 = gap.Field90[1..], Cadence128 = gap.Cadence128[1..]
        };
        check(Read(sparse).Efforts[0].Drop == null, "missing timestamp interrupts recovery");
        var o = new AnalyticsOptions();
        var period = AnalysisPeriod.Create(null, null, today, o)!;
        ActivityRow Run(int days, FitMetrics? fit) => new() { Id = Guid.NewGuid(), Date = today.AddDays(-days),
            Type = ActivityType.Running, DistanceKm = 3, Pace = 400, DurationSeconds = 1200, HeartRate = 150,
            HasFit = true, FitMetrics = fit };
        var older = m with { Zones = m.Zones! with { LowerBounds = [100, 120, 140, 160, 180] } };
        var report = AnalysisEngine.Calculate(new(period, o, [Run(0,w), Run(7,m), Run(14,older),
            Run(20, null), Run(21, m with { Version = 2 }), Run(50,null) with { HasFit = false }], default));
        var f = report.Fit!;
        check(f is { Sessions: 5, Pending: 2, Efficiency.Value: 1, Drift.Valid: 2, Recovery.Valid: 1,
            Regularity.Valid: 1, Continuous.Valid: 3 }, "one observation per session, incompatible versions");
        check(f.Zones is { Compatible: 2, Changed: 1, TimerMs: 2400000, BelowMs: 40000 }
            && f.Zones.TimeMs[1] == 820000, "only matching thresholds aggregate");
        check(f.Recovery.Trend.Samples[0].Missing == o.TrendSessions - 1 &&
            f.Recovery.Trend.Status == Finding.Insufficient && f.Recovery.Latest!.Value == 24, "sparse description");
        check(report.Insights.Single(i => i.Code == "run.heartRate").Samples[0].Valid == 1,
            "pre-FIT comparable history retained");
        check(AnalysisEngine.Calculate(new(period, o, [Run(0,null) with { HasFit = false }], default)).Fit == null,
            "no FIT prompts on JSON alone");
    }
}
