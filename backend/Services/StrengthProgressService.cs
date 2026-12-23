using Microsoft.EntityFrameworkCore;
using Progress.Api.Data;
using Progress.Api.Models;
using static Progress.Api.Services.StrengthCalculator;

namespace Progress.Api.Services;

public sealed class StrengthProgressService(ProgressDbContext db)
{
    public record ExerciseChoice(string Name, DateOnly LastDate);
    public record SetEntry(Guid ExerciseId, string ExerciseName, int ExerciseOrder, int SetNumber,
        int Reps, double? WeightKg, int? DurationSeconds, SetSide? Side, double? VolumeKg);
    public record Session(Guid ActivityId, DateOnly Date, List<SetEntry> Sets,
        int SetCount, long? KnownWeightReps, double? VolumeKg, double? BestWeightKg);
    public record PersonalRecord(Guid ActivityId, DateOnly Date, double Value, double? WeightKg,
        long? Reps, Guid? ExerciseId, int? SetNumber, SetSide? Side);
    public record Records(PersonalRecord? HeaviestWeight, PersonalRecord? MostRepsAtAnyWeight,
        PersonalRecord? HighestSetVolume, PersonalRecord? HighestSessionVolume);
    public record ChartPoint(Guid ActivityId, DateOnly Date, double? WeightKg);
    public record Progress(string Name, List<Session> Sessions, Records Prs, List<ChartPoint> Series);

    // Compare in .NET so grouping is exactly Trim + OrdinalIgnoreCase, independent
    // of SQL collation (which can also equate accents or other distinct names).
    // Only thin exercise metadata is read here; sets are fetched for the selected group.
    private Task<List<ExerciseRow>> Exercises(CancellationToken ct) =>
        (from e in db.Set<StrengthExercise>().AsNoTracking()
         join a in db.Activities.AsNoTracking() on e.ActivityId equals a.Id
         where a.Type == ActivityType.Strength
         orderby a.Date, a.CreatedAt, a.Id, e.Order, e.Id
         select new ExerciseRow { Id = e.Id, ActivityId = a.Id, Name = e.ExerciseName,
             ExerciseOrder = e.Order, Date = a.Date, CreatedAt = a.CreatedAt }).ToListAsync(ct);

    public async Task<List<ExerciseChoice>> ListAsync(CancellationToken ct) =>
        Choices(await Exercises(ct));

    public async Task<Progress?> GetAsync(string name, CancellationToken ct)
    {
        var exercises = (await Exercises(ct)).Where(e =>
            string.Equals(e.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (exercises.Count == 0) return null;
        var ids = exercises.Select(e => e.Id).ToArray();
        var sets = await db.Set<StrengthSet>().AsNoTracking().Where(s => ids.Contains(s.StrengthExerciseId))
            .Select(s => new SetRow { StrengthExerciseId = s.StrengthExerciseId, SetNumber = s.SetNumber,
                Reps = s.Reps, WeightKg = s.WeightKg, DurationSeconds = s.DurationSeconds, Side = s.Side })
            .ToListAsync(ct);
        return Calculate(exercises, sets);
    }
}
