using System.Text.Json;
using System.Text.Json.Serialization;
using Progress.Api.Analytics;
using Progress.Api.Models;

internal static class UiFixtures
{
    // Generate real wire-format responses in memory for the isolated frontend tests.
    public static void Write()
    {
        var today = new DateOnly(2026, 12, 20);
        var options = new AnalyticsOptions();
        var rows = new List<ActivityRow>();
        var sets = new List<StrengthRow>();
        AnalysisReport Report(string? from = null, string? to = null, bool detail = false) =>
            AnalysisEngine.Calculate(new(AnalysisPeriod.Create(from, to, today, options)!, options, rows, default),
                detail ? sets : null);
        var empty = Report();
        for (var week = 0; week < 12; week++)
        {
            if (week == 5) continue;
            for (var n = 0; n < 4; n++)
            {
                var id = new Guid(week * 4 + n + 1, 0, 0, new byte[8]);
                var date = today.AddDays(7 * (week - 11) + 2 * n - 6);
                if (n == 1)
                {
                    rows.Add(new() { Id = id, Date = date, Type = ActivityType.Strength, DurationSeconds = 2100,
                        Energy = 3, Mood = 4, Rpe = 5 });
                    sets.Add(new() { ActivityId = id, Date = date, ExerciseId = id, Name = "Press / tríceps",
                        WeightKg = 12 + week, Reps = 8, Side = SetSide.Both, SetNumber = 1 });
                    continue;
                }
                var km = n == 3 ? 10 + week % 4 : 5 + week % 3;
                var pace = 395 - week * 2 + n;
                rows.Add(new() { Id = id, Date = date, Type = ActivityType.Running, DurationSeconds = km * pace,
                    DistanceKm = km, RunningSeconds = km * pace - 60, WalkingSeconds = 60, HeartRate = 143 + n,
                    Rpe = 4 + week % 2, Energy = 2 + week % 3, Mood = 4, Pace = pace, TrainingLoad = 40 + week,
                    Ascent = 3 * km, Power = 200 + week, Cadence = 160 + n, Stride = 1.08 });
            }
        }
        var steady = FitMetrics.Calculate(FitChecks.Example());
        var workout = FitMetrics.Calculate(FitChecks.Example(true));
        var example = new ActivityRow { Id = Guid.NewGuid(), Date = today, Type = ActivityType.Running,
            DistanceKm = 3, Pace = 400, DurationSeconds = 1200, HeartRate = 150, HasFit = true, FitMetrics = workout };
        var fit = AnalysisEngine.Calculate(new(AnalysisPeriod.Create(null, null, today, options)!, options,
            Enumerable.Range(0, 9).Select(i => example with { Id = Guid.NewGuid(), Date = today.AddDays(-7*i),
                HeartRate = 148 + i, FitMetrics = i % 3 == 0 ? workout : steady with { LongestSeconds = 1200 - 20*i,
                    Zones = i == 8 ? steady.Zones! with { LowerBounds = [98, 118, 138, 158, 178] } : steady.Zones } }), default));
        var sparse = AnalysisEngine.Calculate(new(AnalysisPeriod.Create(null, null, today, options)!, options,
            [example with { FitMetrics = workout with { Zones = null } }], default));
        var data = new { empty, fit, sparse, full = Report(), strength = Report(detail: true),
            extended = Report("2026-07-06", "2026-12-20"), first = AnalysisEngine.Calculate(new(AnalysisPeriod.Create("2026-12-20", "2026-12-20", today, options)!,
                options, [rows.Last()], default)),
            partial = Report("2026-12-07", "2026-12-20") };
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        json.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        Console.WriteLine(JsonSerializer.Serialize(data, json));
    }
}
