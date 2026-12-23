using Progress.Api.Models;
using Progress.Api.Services;
using static Progress.Api.Services.StrengthCalculator;
using static Progress.Api.Services.StrengthProgressService;

namespace Progress.Api.Analytics;

// Flat set projection, without loading an activity or exercise graph.
internal sealed class StrengthRow
{
    public Guid ActivityId { get; init; }
    public DateOnly Date { get; init; }
    public DateTime CreatedAt { get; init; }
    public string Name { get; init; } = "";
    public int ExerciseOrder { get; init; }
    public Guid SetId { get; init; }
    public Guid ExerciseId { get; init; }
    public int SetNumber { get; init; }
    public int Reps { get; init; }
    public double? WeightKg { get; init; }
    public int? DurationSeconds { get; init; }
    public SetSide? Side { get; init; }

    public ExerciseRow Exercise() => new() { Id = ExerciseId, ActivityId = ActivityId, Date = Date,
        CreatedAt = CreatedAt, Name = Name, ExerciseOrder = ExerciseOrder };
    public SetRow Set() => new() { StrengthExerciseId = ExerciseId, SetNumber = SetNumber, Reps = Reps,
        WeightKg = WeightKg, DurationSeconds = DurationSeconds, Side = Side };
}

internal sealed record ExerciseAnalysis(string Name, int Sessions, int Sets, int WithWeight, double? VolumeKg,
    Records Prs, Insight[] Comparisons);
internal sealed record StrengthSummary(int Sessions, int ActiveWeeks, bool DetailsRequested,
    int? ExerciseCount, ExerciseAnalysis[] Exercises);

internal static class StrengthMetrics
{
    public static StrengthSummary Calculate(AnalysisData data, IReadOnlyList<StrengthRow>? rows)
    {
        var sessions = data.Selected.Where(x => x.Type == ActivityType.Strength).ToArray();
        var weeks = data.Weeks.Count(w => w.StrengthSessions > 0);
        if (sessions.Length > 0)
            data.Insights.Add(Trends.Weekly(data, "strength.frequency", "strength", "Frecuencia de fuerza",
                "sesiones", "Número de sesiones en semanas con fuerza registrada.", sessions.Length,
                sessions.Select(s => s.Reference(1)).ToArray(), WeeklyStatistic.Count));
        if (rows == null) return new(sessions.Length, weeks, false, null, []);
        var ids = sessions.Select(s => s.Id).ToHashSet();
        var sets = rows.Where(r => ids.Contains(r.ActivityId)).ToArray();
        var exercises = Order(sets.DistinctBy(s => s.ExerciseId).Select(s => s.Exercise()));
        var lookup = sets.ToLookup(s => s.ExerciseId);
        var groups = exercises.GroupBy(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Max(e => e.Date)).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var analyses = new List<ExerciseAnalysis>();
        data.Coverage.Add(new("knownWeightSets", sets.Count(s => s.WeightKg.HasValue), sets.Length));
        foreach (var group in groups.Take(AnalyticsOptions.EvidenceLimit))
        {
            data.Cancellation.ThrowIfCancellationRequested();
            var progress = StrengthCalculator.Calculate(group.ToList(), group.SelectMany(e => lookup[e.Id]).Select(s => s.Set()));
            var observations = progress.Sessions.SelectMany(s => s.Sets.Select(set => new Observation(s, set))).ToArray();
            var comparisons = new List<Insight>();
            void Compare(string code, string title, string unit, Func<SetEntry, bool> valid,
                Func<SetEntry, Condition> condition, Func<SetEntry, double> select)
            {
                var mostFrequent = observations.Where(x => valid(x.Set)).GroupBy(x => condition(x.Set))
                    .OrderByDescending(g => g.Select(x => x.Session.ActivityId).Distinct().Count()).FirstOrDefault();
                if (mostFrequent == null) return;
                var sample = mostFrequent.GroupBy(x => x.Session.ActivityId)
                    .Select(g => new Evidence(g.Key, g.First().Session.Date, g.Max(x => select(x.Set)))).ToArray();
                comparisons.Add(Trends.Weekly(data, "strength." + code, "strength", title, unit,
                    "Mejor valor por sesión en la condición más frecuente. " + mostFrequent.Key.Description(),
                    progress.Sessions.Count, sample));
            }
            Compare("weight", "Peso a iguales repeticiones", "kg", s => s.WeightKg.HasValue && s.Reps > 0,
                s => new(s.Side, s.Reps, null), s => s.WeightKg!.Value);
            Compare("reps", "Repeticiones al mismo peso", "reps", s => s.WeightKg.HasValue && s.Reps > 0,
                s => new(s.Side, null, s.WeightKg), s => s.Reps);
            Compare("duration", "Duración de series por tiempo", "s", s => s.DurationSeconds > 0 && s.Reps == 0,
                s => new(s.Side, null, s.WeightKg), s => s.DurationSeconds!.Value);
            var overflow = progress.Sessions.Any(s => s.KnownWeightReps != null && s.VolumeKg == null);
            analyses.Add(new(progress.Name, progress.Sessions.Count, observations.Length,
                observations.Count(x => x.Set.WeightKg.HasValue),
                overflow ? null : Statistics.Sum(progress.Sessions.Select(s => s.VolumeKg)),
                progress.Prs, comparisons.ToArray()));
        }
        return new(sessions.Length, weeks, true, groups.Length, analyses.ToArray());
    }

    private sealed record Observation(Session Session, SetEntry Set);
    private sealed record Condition(SetSide? Side, int? Reps, double? Kg)
    {
        public string Description()
        {
            var side = Side switch { SetSide.Left => "izquierdo", SetSide.Right => "derecho",
                SetSide.Both => "ambos", _ => "sin especificar" };
            var load = Reps != null ? $"{Reps} repeticiones" : Kg != null ? $"{Kg} kg" : "peso desconocido";
            return $"Lado {side}, {load}.";
        }
    }
}
