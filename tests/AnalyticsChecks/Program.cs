using Progress.Api.Models;
using static Progress.Api.Services.StrengthCalculator;

if (args.Contains("--ui-fixtures"))
{
    UiFixtures.Write();
    return;
}

if (args is ["--fit-stdin"])
{
    while (Console.ReadLine() is string line)
    {
        var series = System.Text.Json.JsonSerializer.Deserialize<FitSeries>(line, FitSeries.Json)!;
        series.Validate();
        var summary = Progress.Api.Analytics.FitMetrics.Calculate(series);
        Console.WriteLine($"samples={summary.Samples} continuous={summary.LongestSeconds != null} " +
            $"recovery={summary.Efforts.Count(e => e.Drop != null)}/{summary.Efforts.Length} " +
            $"equivalent={summary.Regularity?.Numbers.Length ?? 0} zones={summary.Zones != null}");
    }
    return;
}

var checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    checks++;
}

var today = new DateOnly(2026, 1, 4);
void StrengthRecords()
{
    ExerciseRow Entry(string name, int order, Guid activity, int day = 0) => new()
    {
        Id = Guid.NewGuid(), ActivityId = activity, Date = today.AddDays(day),
        Name = name, ExerciseOrder = order
    };
    SetRow Set(ExerciseRow e, int number, int reps, double? weight) => new()
    {
        StrengthExerciseId = e.Id, SetNumber = number, Reps = reps, WeightKg = weight, Side = SetSide.Left
    };
    var a = Entry(" Tríceps ", 1, Guid.NewGuid());
    var b = Entry("TRÍCEPS", 2, a.ActivityId);
    var c = Entry("Tríceps", 1, Guid.NewGuid());
    c.CreatedAt = DateTime.UnixEpoch;
    var d = Entry("Tríceps", 1, Guid.NewGuid(), 1);
    var rows = Order([d, b, c, a]);
    Check(Choices([..rows, Entry("Triceps", 1, Guid.NewGuid())]).Count == 2, "Trim, case and accents");
    var result = Calculate(rows, [Set(d, 1, 20, null), Set(b, 1, 2, 5), Set(a, 2, 6, 0),
        Set(c, 1, 4, 5), Set(a, 1, 4, 5)]);
    Check(result.Name == "Tríceps" && result.Sessions.Count == 3 && result.Sessions[0].SetCount == 3,
        "multiple entries and sessions on one day");
    Check(result.Prs.HeaviestWeight?.ExerciseId == a.Id && result.Prs.MostRepsAtAnyWeight?.Value == 20 &&
          result.Prs.HighestSetVolume is { Value: 20, Side: SetSide.Left } &&
          result.Prs.HighestSessionVolume is { Value: 30, Reps: 12 }, "four records, ties and side");
    Check(result.Sessions.Last().VolumeKg == null && result.Series.Last().WeightKg == null, "unknown weight");
    Check(Calculate([a], [Set(a, 1, 2, 0)]).Prs.HighestSetVolume?.Value == 0, "known zero");
    Check(Calculate([a], [Set(a, 1, 2, double.MaxValue)]).Prs.HighestSessionVolume == null, "overflow");
    Check(Calculate([a], [Set(a, 1, 0, 3)]).Prs is { MostRepsAtAnyWeight: null, HeaviestWeight.Value: 3 },
        "weighted timed sets");
}
StrengthRecords();
StatisticsChecks.Run(Check, today);
TrainingChecks.Run(Check, today);
RunningChecks.Run(Check, today);
CatalogChecks.Run(Check, today);
FitChecks.Run(Check, today);
if (!args.Contains("--no-sql")) await ProjectionChecks.Run(Check, today);
await HttpChecks.Run(Check, today);
Console.WriteLine($"{checks} analytics checks passed.");
if (args.Contains("--measure")) Measurements.Run(today);
