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
    var fitRun = new Activity { Date = day, DurationSeconds = 2, Type = ActivityType.Running,
        FitHash = new string('a', 64), Commune = "Comuna de prueba" };
    fitRun.Running = new() { ActivityId = fitRun.Id };
    var series = new FitSeries(1, 2000, 2, [0, 1], [0, 10], [0, 100], [1, 2], [126, null],
        [0, 128], [0, 200], [null, 1], [], [], [], null, null);
    fitRun.FitArchive = series.Compress();
    var fitPath = await Save([fitRun], [], password);
    using (var fitFile = File.OpenRead(fitPath))
        Check(OfflineRecovery.Simulate(fitFile, password, new MemorySandbox()) is { Documents: 2, Fragments: 1 },
            "FIT detail verified separately from activity");
    File.Delete(fitPath);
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
    Reject<InvalidDataException>(() => used.Read("body-" + body.Id), "release final readback buffer");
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

    // Exercise the same hidden passphrase reader as the console, entirely in memory.
    string phrase = Convert.ToBase64String(password);
    string second = Convert.ToBase64String(otherPassword);
    var cliCopy = await Save([run, force], [body], System.Text.Encoding.UTF8.GetBytes(phrase));
    var cliReference = await Save([run], [], System.Text.Encoding.UTF8.GetBytes(second));
    var log = new StringWriter();
    int Command(string[] args, string? keys = "", CancellationToken token = default)
    {
        var input = new Queue<char>(keys ?? "");
        ConsoleKeyInfo Read()
        {
            char c = input.Dequeue();
            return new(c, c switch { '\r' => ConsoleKey.Enter, '\u001b' => ConsoleKey.Escape, _ => ConsoleKey.A },
                false, false, false);
        }
        return RecoveryCommand.Run(args, keys is null ? null : Read, log, token);
    }

    Check(Command(["--help"], null) == 0, "offline help");
    Check(Command(["inspect", "--file", cliCopy], phrase + "\r") == 0 &&
        log.ToString().Contains("Actividades 2, mediciones 1") &&
        log.ToString().Contains("JSON original 1, vueltas 1, ejercicios 1, series 1"), "aggregate CLI inspection");
    Check(Command(["verify", "--file", cliCopy], phrase + "\r") == 0, "offline verify command");
    Check(Command(["dry-run", "--file", cliCopy, "--target", "empty-memory"], phrase + "\r") == 0 &&
        log.ToString().Contains("Documentos 3, fragmentos 0"), "explicit in-memory dry run");
    Check(Command(["dry-run", "--file", cliCopy, "--against", cliReference], phrase + "\r" + second + "\r") == 3 &&
        log.ToString().Contains("idénticos 1"), "block occupied reference even for identical records");
    Check(Command(["dry-run", "--file", cliCopy]) == 2 &&
        Command(["dry-run", "--file", cliCopy, "--target", "production"]) == 2 &&
        Command(["restore", "--file", cliCopy]) == 2, "no implicit target or persistent command");
    Check(Command(["verify", "--file", cliCopy, "--password", phrase]) == 2 &&
        Command(["inspect", "--file", cliCopy], null) == 2, "reject arguments with passwords and redirected input");
    Check(Command(["verify", "--file", cliCopy], "\u001b") == 130, "escape cancels hidden input");
    Check(Command(["verify", "--file", cliCopy], token: new CancellationToken(true)) == 130, "CLI cancellation");
    Check(Command(["inspect", "--file", cliCopy + ".partial"]) == 1 &&
        Command(["verify", "--file", "https://example.invalid/a.trazo-backup"]) == 1, "reject partial and remote paths");
    Check(new[] { cliCopy, cliReference, phrase, second, run.Id.ToString(), run.Notes!, body.Notes! }
        .All(secret => !log.ToString().Contains(secret)), "no sensitive data in CLI output");
    log.GetStringBuilder().Clear();
    Check(Command(["inspect", "--file", cliCopy], second + "\r") == 1 &&
        !log.ToString().Contains("Actividades"), "wrong password reveals no counts");
    Check(Command(["verify", "--file", cliCopy], phrase + "\r") == 0 &&
        new[] { cliCopy, phrase, second, run.Id.ToString(), run.Notes!, body.Notes! }
            .All(secret => !log.ToString().Contains(secret)), "redacted verification and failure output");
    Check(folder.EnumerateFiles().Count() == 7, "no plaintext staging, report or output files");

    var scalePath = Path.Combine(folder.FullName, "scale.trazo-backup");
    var many = Enumerable.Range(0, 10_000).Select(_ => new Activity { Date = day }).ToAsyncEnumerable();
    var scaleReport = await PortableBackup.CreateAsync(scalePath, password, new(1, stamp, 10_000, 0),
        many, AsyncEnumerable.Empty<BodyMeasurement>());
    using var scaleFile = File.OpenRead(scalePath);
    var scaleResult = OfflineRecovery.Simulate(scaleFile, password, new MemorySandbox());
    Check(scaleResult.Manifest == scaleReport.Manifest && scaleResult.Documents == 10_000 &&
        scaleResult.Fragments == 0, "10,000 synthetic activities verified and rehearsed");
}
finally
{
    CryptographicOperations.ZeroMemory(password);
    CryptographicOperations.ZeroMemory(otherPassword);
    foreach (var item in folder.EnumerateFiles("*.trazo-backup")) item.Delete();
    folder.Delete();
}
Console.WriteLine($"Total {passed} synthetic recovery checks");
