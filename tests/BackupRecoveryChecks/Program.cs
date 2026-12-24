using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Progress.Api.Models;
using Trazo.Backup;
using Trazo.Backup.Recovery;

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception("FAIL " + message);
    Console.WriteLine($"PASS {++passed} {message}");
}
void Reject<T>(Action action, string message) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, message); return; }
    throw new Exception("Accepted invalid input: " + message);
}

var folder = Directory.CreateTempSubdirectory("trazo-recovery-synthetic-");
var password = RandomNumberGenerator.GetBytes(32);
var otherPassword = RandomNumberGenerator.GetBytes(32);
var stamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
var day = DateOnly.FromDateTime(stamp);
using var raw = JsonDocument.Parse("""{ "duplicate":1,"duplicate":2, "unknown":[1e200000,9007199254740993,"ñ🚴\u0000"] }""");
var run = new Activity
{
    Type = ActivityType.Running, Date = day, RawPayload = raw, Notes = "private-synthetic-note",
    CreatedAt = DateTime.SpecifyKind(stamp.AddTicks(13), DateTimeKind.Unspecified), UpdatedAt = stamp
};
run.Running = new() { ActivityId = run.Id, DistanceKm = 1.25, Laps = [new() { ActivityId = run.Id, LapNumber = 1 }] };
var force = new Activity { Type = ActivityType.Strength, Date = day };
var exercise = new StrengthExercise { ActivityId = force.Id, ExerciseName = "synthetic" };
exercise.Sets.Add(new() { StrengthExerciseId = exercise.Id, SetNumber = 1, Reps = 5, Side = SetSide.Left });
force.Exercises.Add(exercise);
var body = new BodyMeasurement { WeightKg = 70.123, Date = day, Notes = "medición sintética" };
var noise = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1_600_000));
using var large = JsonDocument.Parse($"\"{noise}\"");
var walk = new Activity { Type = ActivityType.Walking, Date = day, RawPayload = large };
walk.Walking = new() { ActivityId = walk.Id, Steps = 125 };

async Task<string> Save(Activity[] activities, BodyMeasurement[] measurements, byte[] key)
{
    var path = Path.Combine(folder.FullName, $"{Guid.NewGuid():N}.trazo-backup");
    await PortableBackup.CreateAsync(path, key, new(1, stamp, activities.Length, measurements.Length),
        activities.ToAsyncEnumerable(), measurements.ToAsyncEnumerable());
    return path;
}
try
{
    var path = await Save([run, force], [body], password);
    var bytes = File.ReadAllBytes(path);
    var fragmented = await Save([walk], [], password);
    var empty = await Save([], [], password);
    var result = OfflineRecovery.Simulate(new MemoryStream(bytes), password, new MemorySandbox());
    Check(result is { Documents: 3, Fragments: 0, DocumentBytes: > 0 } &&
        result.Manifest is { Activities: 2, Measurements: 1 }, "historical timestamps, exact JSON, laps, sets and measurement");
    using (var stream = File.OpenRead(fragmented))
    {
        var big = OfflineRecovery.Simulate(stream, password, new MemorySandbox());
        Check(big.Fragments > 1 && big.Documents == big.Fragments + 1 && big.DocumentBytes > 2_000_000,
            "fragment and reassemble high-entropy >2 MB JSON");
    }
    using (var stream = File.OpenRead(empty))
        Check(OfflineRecovery.Simulate(stream, password, new MemorySandbox()).Documents == 0, "empty archive");

    var pristine = new TestTarget();
    Reject<InvalidDataException>(() => OfflineRecovery.Simulate(new MemoryStream(bytes), otherPassword, pristine), "wrong phrase");
    Reject<InvalidDataException>(() => OfflineRecovery.Simulate(new MemoryStream(bytes[..^1]), password, pristine), "truncated archive");
    Reject<InvalidDataException>(() => OfflineRecovery.Simulate(new MemoryStream([.. bytes, 0]), password, pristine), "trailing bytes");
    Check(pristine.Count == 0, "failed verification never reaches sandbox");
    Reject<InvalidDataException>(() => OfflineRecovery.Simulate(
        new SwitchedArchive(bytes, File.ReadAllBytes(empty)), password, pristine), "replacement between passes");
    foreach (var blocked in new TestTarget[] {
        new() { Identity = "production" }, new() { Identity = "" }, new() { Isolated = false },
        new() { Existing = 1 }, new() { Readable = false }, new() { Creatable = false } })
    {
        int count = blocked.Count;
        Reject<InvalidOperationException>(() => OfflineRecovery.Simulate(new MemoryStream(bytes), password, blocked),
            "reject missing, production, shared, occupied or inaccessible target");
        Check(blocked.Count == count, "blocked target unchanged");
    }
    var used = new TestTarget();
    OfflineRecovery.Simulate(new MemoryStream(bytes), password, used);
    Reject<InvalidOperationException>(() => OfflineRecovery.Simulate(new MemoryStream(bytes), password, used), "no overwrite or reuse");
    Reject<InvalidDataException>(() => used.Create(run.Id.ToString(), []), "create-only IDs");

    var changed = new TestTarget();
    changed.OnRead = (_, data) => { changed.Existing++; return data; };
    Reject<InvalidOperationException>(() => OfflineRecovery.Simulate(new MemoryStream(bytes), password, changed), "unexpected target growth");
    var denied = new TestTarget();
    denied.OnRead = (id, data) => { if (id.StartsWith("body-")) denied.Readable = false; return data; };
    Reject<InvalidOperationException>(() => OfflineRecovery.Simulate(new MemoryStream(bytes), password, denied), "post-recovery access lost");

    void Corrupt(string prefix, string field, JsonNode value, string message, string? input = null)
    {
        var target = new TestTarget();
        target.OnRead = (id, data) =>
        {
            if (!id.StartsWith(prefix, StringComparison.Ordinal)) return data;
            var node = JsonNode.Parse(data)!;
            node[field] = value.DeepClone();
            return JsonSerializer.SerializeToUtf8Bytes(node);
        };
        using var stream = File.OpenRead(input ?? path);
        Reject<InvalidDataException>(() => OfflineRecovery.Simulate(stream, password, target), message);
    }
    Corrupt(run.Id.ToString(), "notes", "changed", "activity hash mismatch");
    Corrupt(run.Id.ToString(), "rawPayloadJson", "{}", "raw JSON mismatch");
    Corrupt("body-", "weightKg", 99, "measurement hash mismatch");
    Corrupt("body-", "ownerId", "system:dataprotection", "foreign partition");
    Corrupt("payload-", "data", "AAAA", "damaged fragment", fragmented);

    using var cancel = new CancellationTokenSource();
    var stopping = new TestTarget { OnRead = (_, data) => { cancel.Cancel(); return data; } };
    Reject<OperationCanceledException>(() => OfflineRecovery.Simulate(new MemoryStream(bytes), password, stopping, cancel.Token),
        "cancel during rehearsal");

    var identical = await Save([force, run], [body], otherPassword);
    var mixed = await Save([force, new Activity { Date = day }],
        [new BodyMeasurement { Id = body.Id, Date = day, WeightKg = 70.124 }], otherPassword);
    Comparison Compare(string reference, byte[] key)
    {
        using var source = File.OpenRead(path);
        using var other = File.OpenRead(reference);
        return OfflineRecovery.Compare(source, password, other, key);
    }
    Check(Compare(identical, otherPassword) == new Comparison(0, 3, 0, 0), "order-independent content comparison");
    Check(Compare(mixed, otherPassword) == new Comparison(1, 1, 1, 1), "new, identical, conflicting and target-only records");
    Check(Compare(empty, password) == new Comparison(3, 0, 0, 0), "empty target comparison");
    Reject<InvalidDataException>(() => Compare(mixed, password), "independently verify comparison archive");
    Check(File.ReadAllBytes(path).SequenceEqual(bytes), "input unchanged");
}
finally
{
    CryptographicOperations.ZeroMemory(password);
    CryptographicOperations.ZeroMemory(otherPassword);
    foreach (var item in folder.EnumerateFiles("*.trazo-backup")) item.Delete();
    folder.Delete();
}
Console.WriteLine($"Total {passed} synthetic recovery checks");
