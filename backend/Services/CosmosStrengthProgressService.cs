using static Progress.Api.Services.StrengthCalculator;
using Progress.Api.Persistence;
using static Progress.Api.Services.StrengthProgressService;

namespace Progress.Api.Services;

public sealed class CosmosStrengthProgressService(CosmosRecordStore store)
{
    private async Task<List<ExerciseRow>> Exercises(CancellationToken ct)
    {
        var rows = await store.QueryAsync<ExerciseRow>("""
            SELECT e.id, c.id AS activityId, e.exerciseName AS name, e["order"] AS exerciseOrder,
              c.date, c.createdAt
            FROM c JOIN e IN c.exercises
            WHERE c.documentType = "activity" AND c.type = "Strength"
            """, ct: ct);
        // Keep exactly Trim + OrdinalIgnoreCase in .NET, avoiding different
        // Unicode/collation semantics in a database-side text comparison.
        return Order(rows);
    }

    public async Task<List<ExerciseChoice>> ListAsync(CancellationToken ct) =>
        Choices(await Exercises(ct));

    public async Task<StrengthProgressService.Progress?> GetAsync(string name, CancellationToken ct)
    {
        var exercises = (await Exercises(ct)).Where(e =>
            string.Equals(e.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (exercises.Count == 0) return null;
        var ids = exercises.Select(e => e.Id.ToString()).ToArray();
        // Select only the matching sets; no activity payload or unrelated exercise
        // history is loaded. Array parameterization also handles arbitrary names.
        var sets = await store.QueryAsync<SetRow>("""
            SELECT e.id AS strengthExerciseId, s.setNumber, s.reps, s.weightKg, s.durationSeconds, s.side
            FROM c JOIN e IN c.exercises JOIN s IN e.sets
            WHERE c.documentType = "activity" AND c.type = "Strength" AND ARRAY_CONTAINS(@ids, e.id)
            """, new Dictionary<string, object?> { ["ids"] = ids }, ct);
        return Calculate(exercises, sets);
    }
}
