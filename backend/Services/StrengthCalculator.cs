using Progress.Api.Models;
using static Progress.Api.Services.StrengthProgressService;

namespace Progress.Api.Services;

internal static class StrengthCalculator
{
    public static List<ExerciseRow> Order(IEnumerable<ExerciseRow> rows) =>
        rows.OrderBy(e => e.Date).ThenBy(e => e.CreatedAt)
            .ThenBy(e => e.ActivityId, SqlGuidComparer.Instance).ThenBy(e => e.ExerciseOrder)
            .ThenBy(e => e.Id, SqlGuidComparer.Instance).ToList();

    public static List<ExerciseChoice> Choices(IEnumerable<ExerciseRow> rows) =>
        rows.GroupBy(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase)
        .Select(g => new ExerciseChoice(g.Key, g.Max(e => e.Date)))
        .OrderByDescending(e => e.LastDate).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();

    // Input is ordered and scoped to one exercise name. A session is an activity,
    // even when the same exercise appears in multiple entries on the same day.
    public static StrengthProgressService.Progress Calculate(IReadOnlyList<ExerciseRow> exercises, IEnumerable<SetRow> sets)
    {
        var byExercise = sets.ToLookup(s => s.StrengthExerciseId);
        var sessions = exercises.GroupBy(e => e.ActivityId).Select(group =>
        {
            var entries = group.SelectMany(e => byExercise[e.Id].OrderBy(s => s.SetNumber)
                .Select(s => new SetEntry(e.Id, e.Name, e.ExerciseOrder, s.SetNumber, s.Reps, s.WeightKg,
                    s.DurationSeconds, s.Side, s.WeightKg.HasValue && s.Reps > 0 ? Finite(s.WeightKg.Value * s.Reps) : null))).ToList();
            var weighted = entries.Where(s => s.WeightKg.HasValue && s.Reps > 0).ToList();
            // Missing weights stay unknown. An actual weight of zero remains zero.
            return new Session(group.Key, group.First().Date, entries, entries.Count,
                weighted.Count == 0 ? null : weighted.Sum(s => (long)s.Reps),
                weighted.Count == 0 || weighted.Any(s => s.VolumeKg is null) ? null : Finite(weighted.Sum(s => s.VolumeKg!.Value)),
                entries.Select(s => s.WeightKg).DefaultIfEmpty().Max());
        }).ToList();
        var candidates = sessions.SelectMany(session => session.Sets.Select(set => (session, set))).ToList();
        PersonalRecord? Best(Func<SetEntry, double?> metric)
        {
            // Stable ordering above makes ties resolve to the earliest session, then
            // CreatedAt, ActivityId, exercise order/id and set number. No stored PR cache.
            var best = candidates.Where(x => metric(x.set).HasValue)
                .OrderByDescending(x => metric(x.set)).FirstOrDefault();
            return best.set is null ? null : new(best.session.ActivityId, best.session.Date,
                metric(best.set)!.Value, best.set.WeightKg, best.set.Reps, best.set.ExerciseId, best.set.SetNumber, best.set.Side);
        }
        var bestSession = sessions.Where(s => s.VolumeKg.HasValue).OrderByDescending(s => s.VolumeKg).FirstOrDefault();
        var records = new Records(Best(s => s.WeightKg), Best(s => s.Reps > 0 ? s.Reps : null), Best(s => s.VolumeKg),
            bestSession is null ? null : new(bestSession.ActivityId, bestSession.Date, bestSession.VolumeKg!.Value,
                null, bestSession.KnownWeightReps, null, null, null));
        return new(exercises[0].Name.Trim(), sessions, records,
            sessions.Select(s => new ChartPoint(s.ActivityId, s.Date, s.BestWeightKg)).ToList());
    }

    private static double? Finite(double value) => double.IsFinite(value) ? value : null;

    public sealed class ExerciseRow
    {
        public Guid Id { get; set; }
        public Guid ActivityId { get; set; }
        public string Name { get; set; } = "";
        public int ExerciseOrder { get; set; }
        public DateOnly Date { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public sealed class SetRow
    {
        public Guid StrengthExerciseId { get; set; }
        public int SetNumber { get; set; }
        public int Reps { get; set; }
        public double? WeightKg { get; set; }
        public int? DurationSeconds { get; set; }
        public SetSide? Side { get; set; }
    }
}
