using System.Security.Cryptography;
using System.Text.Json;
using Progress.Api.Models;
using Trazo.Backup;

namespace Trazo.Rehearsal;

// No file, endpoint, path or user-provided data input in F1.
internal sealed class SyntheticArchive : IDisposable
{
    internal readonly MemoryStream Content = new();
    internal readonly byte[] Secret = RandomNumberGenerator.GetBytes(32);
    internal const string Json = """{ "sensor":9007199254740993, "x":1, "x":2, "note":"ñ🚴\u0000" }""";

    internal async Task BuildAsync(CancellationToken ct, bool historical = false)
    {
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now,
            TimeZoneInfo.FindSystemTimeZoneById("America/Santiago")));
        using var payload = JsonDocument.Parse(Json);
        var run = new Activity
        {
            Type = ActivityType.Running, Date = today, DurationSeconds = 1800, Rpe = 5,
            Notes = "Carrera sintética", RawPayload = payload, Energy = 4,
            CreatedAt = now, UpdatedAt = now
        };
        run.Running = new()
        {
            ActivityId = run.Id, DistanceKm = 5, AverageHeartRate = 141, TotalDurationSeconds = 1800,
            AveragePaceSecondsPerKm = 360,
            Laps = [new() { ActivityId = run.Id, LapNumber = 1, DistanceKm = 5, DurationSeconds = 1800 }]
        };
        var walk = new Activity { Type = ActivityType.Walking, Date = today, DurationSeconds = 900 };
        walk.Walking = new() { ActivityId = walk.Id, Steps = 1600, DistanceKm = 1.25, TotalDurationSeconds = 900 };
        var force = new Activity { Type = ActivityType.Strength, Date = today, DurationSeconds = 1200 };
        var press = new StrengthExercise { ActivityId = force.Id, ExerciseName = "Press", Order = 1 };
        press.Sets.Add(new() { StrengthExerciseId = press.Id, SetNumber = 1, WeightKg = 20, Reps = 10 });
        force.Exercises.Add(press);
        if (historical)
        {
            // v1 preserves array positions independently of the sporting sequence numbers.
            run.CreatedAt = DateTime.SpecifyKind(now, DateTimeKind.Unspecified);
            run.Running.Laps.Insert(0, new() { ActivityId = run.Id, LapNumber = 2, DistanceKm = 1 });
            press.Sets.Insert(0, new() { StrengthExerciseId = press.Id, SetNumber = 2, Reps = 8 });
            force.Exercises.Insert(0, new() { ActivityId = force.Id, ExerciseName = "Remo", Order = 2 });
        }
        var body = new BodyMeasurement { WeightKg = 70.5, Date = today, Notes = "Medición sintética" };
        await PortableBackup.WriteAsync(Content, Secret, new(1, now, 3, 1),
            new[] { run, walk, force }.ToAsyncEnumerable(), new[] { body }.ToAsyncEnumerable(), ct);
        Content.Position = 0;
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(Secret);
        Content.Dispose();
    }
}
