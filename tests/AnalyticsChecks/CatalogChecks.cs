using System.Text.Json;
using Progress.Api.Analytics;
using Progress.Api.Models;

internal static class CatalogChecks
{
    public static void Run(Action<bool, string> check, DateOnly today)
    {
        var o = new AnalyticsOptions();
        var p = AnalysisPeriod.Create(null, null, today, o)!;
        ActivityRow Row(int day, int n) => new()
        {
            Id = Guid.NewGuid(), Date = today.AddDays(-day), DurationSeconds = 1800 + n,
            Rpe = 3, HeartRate = 150, Pace = 340 + n, Energy = n % 5 + 1, Ascent = 3, DistanceKm = 5
        };
        AnalysisData Data(IEnumerable<ActivityRow> events) => new(p, o, events, default);
        foreach (var n in new[] { 19, 20, 21 })
        {
            var report = AnalysisEngine.Calculate(Data(Enumerable.Range(0, n).Select(i => Row(i, i))));
            check(report.Insights.Count(x => x.Topic == "pattern") == 8 &&
                  (report.Insights.Single(x => x.Code == "relation.energy").Value != null) == (n >= o.Correlation),
                  "predefined exploratory relationships");
            var constant = report.Insights.Single(x => x.Code == "relation.heart");
            check(constant.Status == Finding.Insufficient && constant.Value == null &&
                  (constant.Blocker != null) == (n >= o.Correlation), "constant variable and count");
            check(report.Highlights.Length <= 4 &&
                  report.Insights.Where(x => report.Highlights.Contains(x.Code)).DistinctBy(x => x.Topic).Count() ==
                  report.Highlights.Length, "non-redundant highlights");
        }
        var missing = AnalysisEngine.Calculate(Data([Row(1, 0) with { Pace = 0, HeartRate = 0 }]));
        check(missing.Insights.Where(x => x.Code is "relation.energy" or "relation.heart")
            .All(x => x.Samples[0] is { Valid: 0, Excluded: 1 }), "no correlations on invalid legacy averages");
        var clustered = AnalysisEngine.Calculate(Data(Enumerable.Range(0, 20).Select(i => Row(0, i))));
        check(clustered.Insights.Single(x => x.Code == "relation.energy") is
            { Status: Finding.Insufficient, Blocker: not null, Samples: [{ Valid: 20, Missing: 0 }] },
            "correlation requires observations across days");
        foreach (var n in new[] { 7, 8, 9 })
        {
            var rows = Enumerable.Range(0, n).SelectMany(i => new[] {
                Row(i * 7, 0), Row(i * 7 + 3, 20),
                Row(i * 7 + 1, 0) with { Type = ActivityType.Strength } });
            var report = AnalysisEngine.Calculate(Data(rows));
            var group = report.Insights.Single(x => x.Code == "relation.strength");
            check(group.Samples.All(s => s.Valid == n) && group.Difference == -20 &&
                  (group.Status == Finding.Observed) == (n >= o.PerGroup), "two strength exposure groups");
        }
        var sessions = Enumerable.Range(0, 6).Select(i => Row(i * 7, i) with { Type = ActivityType.Strength }).ToArray();
        StrengthRow Set(ActivityRow x, string name, int reps, double? weight, SetSide side = SetSide.Left) => new()
        {
            Name = name, ExerciseId = Guid.NewGuid(), ActivityId = x.Id, Date = x.Date, Reps = reps,
            DurationSeconds = reps == 0 ? 45 : null, WeightKg = weight, SetNumber = 1, Side = side
        };
        var sets = sessions.SelectMany(x => new[] { Set(x, " Press ", 3, 5), Set(x, "PRESS", 4, 5, SetSide.Right),
            Set(x, "Plancha", 0, null) }).ToArray();
        var result = AnalysisEngine.Calculate(Data(sessions), sets);
        check(result.Insights.Single(x => x.Code == "strength.frequency") is
            { Status: Finding.Unclear, WeeklyValues.Length: 6, Value: 0 }, "weekly strength frequency");
        check(result.Insights.All(x => !string.IsNullOrWhiteSpace(x.Interpretation)), "deterministic descriptions");
        var press = result.Strength.Exercises.Single(x => x.Name.Equals("Press", StringComparison.OrdinalIgnoreCase));
        check(result.Strength is { ActiveWeeks: 6, ExerciseCount: 2 } && press is { Sessions: 6, Sets: 12, VolumeKg: 210 }
              && press.Comparisons.Length == 2 && press.Prs.HighestSessionVolume?.Value == 35, "strength grouping");
        check(press.Comparisons.All(c => c.Samples[0].Valid == 6 && c.Status == Finding.Unclear)
              && result.Strength.Exercises.Any(x => x is { VolumeKg: null, Comparisons: [{ Code: "strength.duration" }] }),
              "comparable side and timed sets");
        var unknown = AnalysisEngine.Calculate(Data([Row(0, 0) with { Pace = double.MaxValue, DistanceKm = double.MaxValue }]));
        check(JsonSerializer.Serialize(unknown).Length > 0 && unknown.Highlights.Length > 0, "serializable sparse response");
        check(AnalysisEngine.Calculate(Data([])).Highlights.Length == 0, "empty highlights");
    }
}
