using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Progress.Api.Models;
using Trazo.Backup;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception($"FAIL {name}");
    Console.WriteLine($"PASS {++passed} {name}");
}

void Reject(Action action, string name)
{
    try { action(); }
    catch (InvalidDataException) { Check(true, name); return; }
    throw new Exception($"Accepted invalid input: {name}");
}

var password = RandomNumberGenerator.GetBytes(32);
var stamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
var day = DateOnly.FromDateTime(stamp);
const string raw = """{ "extra": [1e200000,9007199254740993,0.1234567890123456789012345], "dup":1, "dup":2, "v":"🚴 ñ\u0000" }""";
using var payload = JsonDocument.Parse(raw);
var run = new Activity
{
    Id = Guid.Parse("10000000-0000-0000-0000-000000000001"),
    Type = ActivityType.Running, Date = day, DurationSeconds = 301, Energy = 4, Rpe = 6,
    Notes = "synthetic-private-note", SubjectiveNotes = "¡Ánimo!\n🏃", Mood = 3,
    CreatedAt = stamp, UpdatedAt = stamp.AddTicks(1234), RawPayload = payload
};
run.Running = new()
{
    ActivityId = run.Id, DistanceKm = 1.123456789, AverageHeartRate = 140,
    Laps = [new() { ActivityId = run.Id, LapNumber = 1, DurationSeconds = 301 }]
};
var walk = new Activity
{
    Id = Guid.Parse("20000000-0000-0000-0000-000000000002"),
    Date = day, Type = ActivityType.Walking, CreatedAt = stamp, UpdatedAt = stamp
};
walk.Walking = new() { ActivityId = walk.Id, Steps = 123 };
var strength = new Activity
{
    Id = Guid.Parse("30000000-0000-0000-0000-000000000003"),
    Date = day, Type = ActivityType.Strength, CreatedAt = stamp, UpdatedAt = stamp
};
var exercise = new StrengthExercise
{
    Id = Guid.Parse("40000000-0000-0000-0000-000000000004"),
    ActivityId = strength.Id, ExerciseName = "Flexión", Order = 1
};
exercise.Sets.Add(new()
{
    Id = Guid.Parse("50000000-0000-0000-0000-000000000005"),
    StrengthExerciseId = exercise.Id, SetNumber = 1, Reps = 10, Side = SetSide.Both, WeightKg = 1.25
});
strength.Exercises.Add(exercise);
var measure = new BodyMeasurement
{
    Id = Guid.Parse("60000000-0000-0000-0000-000000000006"),
    Date = day, WeightKg = 70.75, Notes = "Medición sintética"
};
Activity[] source = [run, walk, strength];
BodyMeasurement[] measures = [measure];
var manifest = new BackupManifest(1, stamp, source.Length, measures.Length);

async Task<byte[]> Pack()
{
    using var memory = new MemoryStream();
    await PortableBackup.WriteAsync(memory, password, manifest, source.ToAsyncEnumerable(),
        measures.ToAsyncEnumerable(), default);
    return memory.ToArray();
}

BackupReport Verify(byte[] bytes) => PortableBackup.Verify(new MemoryStream(bytes), password);
byte[] valid = await Pack();
var report = Verify(valid);
// Do not update this fingerprint when the application model changes. Preserve
// the v1 reader and explicitly version any incompatible format changes.
const string v1Digest = "d1934f68050869cd16d9731743ed5ddd091e8227f19da64d0ef4052a29fb8ab6";
Check(report.Sha256 == v1Digest, "v1 synthetic schema fingerprint");
Check(VersionOneChecks.ReadFixture(valid, password, v1Digest), "independent v1 framing and crypto profile");
Check(report.Manifest == manifest && report.Sha256.Length == 64, "manifest, counts, full verification");
byte[] second = await Pack();
var inspection = PortableBackup.Inspect(new MemoryStream(valid), password);
Check(inspection == new BackupInspection(manifest, 1, 1, 1, 1), "verified aggregate inspection");
Reject(() => PortableBackup.Inspect(new MemoryStream(valid[..^1]), password), "inspection requires authenticated end");
int visits = 0;
Reject(() => PortableBackup.ReplayVerified(new MemoryStream(valid[..^1]), password,
    _ => visits++, _ => visits++, default), "no replay of damaged archive");
Check(visits == 0, "no partial replay before verification");
var replay = PortableBackup.ReplayVerified(new MemoryStream(valid), password,
    _ => visits++, _ => visits++, default);
Check(replay == report && visits == 4, "verified replay covers both record types");
Check(!second.SequenceEqual(valid) && Verify(second) == report, "fresh encryption, stable logical digest");
Check(valid.AsSpan().IndexOf("synthetic-private-note"u8) < 0 && valid.AsSpan().IndexOf(password) < 0 &&
    valid.AsSpan().IndexOf("schemaVersion"u8) < 0, "no clear notes, password or manifest");
using (var file = new MemoryStream(valid))
using (var frames = new EncryptedFrames(file, password, writing: false))
{
    frames.Read(4096);
    foreach (var expected in source)
    {
        var json = frames.Read(EncryptedFrames.MaxRecordBytes);
        var actual = Records.Decode<Activity>(json);
        using var doc = actual.RawPayload;
        Check(actual.RawPayloadJson == expected.RawPayloadJson &&
            Records.Encode(actual).SequenceEqual(Records.Encode(expected)) &&
            !Encoding.UTF8.GetString(json).Contains("\"rawPayload\":"),
            $"exact {expected.Type} with IDs, nested metrics and authoritative raw text");
    }
    Check(Records.Decode<BodyMeasurement>(frames.Read(4096)) is { WeightKg: 70.75, BodyFatPercentage: null } m &&
        m.Id == measure.Id && m.Date == day && m.Notes == measure.Notes, "measurement and nullable fields");
}

Reject(() => PortableBackup.Verify(new MemoryStream(valid), RandomNumberGenerator.GetBytes(32)), "wrong password");
byte[] Flip(int offset)
{
    var copy = valid.ToArray();
    copy[offset] ^= 1;
    return copy;
}
foreach (var offset in new[] { 0, 7, 8, 24, 48, 52, 56, valid.Length / 2, valid.Length - 1 })
    Reject(() => Verify(Flip(offset)), $"tamper at offset {offset}");

int Next(int offset) => offset + 8 + BinaryPrimitives.ReadInt32LittleEndian(valid.AsSpan(offset + 4));
int first = Next(48), next = Next(first), third = Next(next);
foreach (int length in new[] { 0, 47, 48, first, next, valid.Length - 1 })
    Reject(() => Verify(valid[..length]), $"truncated at {length}");
Reject(() => Verify([.. valid, 0]), "trailing byte");
Reject(() => Verify([.. valid[..first], .. valid[next..]]), "deleted record");
Reject(() => Verify([.. valid[..next], .. valid[first..]]), "replayed record");
Reject(() => Verify([.. valid[..first], .. valid[next..third], .. valid[first..next], .. valid[third..]]), "reordered records");
var oversized = valid.ToArray();
BinaryPrimitives.WriteInt32LittleEndian(oversized.AsSpan(first), int.MaxValue);
Reject(() => Verify(oversized), "bounded decoded size");
var negative = valid.ToArray();
BinaryPrimitives.WriteInt32LittleEndian(negative.AsSpan(52), -1);
Reject(() => Verify(negative), "negative encrypted size");

byte[] Authenticated(BackupManifest head, string digest, bool final)
{
    using var memory = new MemoryStream();
    using var frames = new EncryptedFrames(memory, password, writing: true);
    frames.WriteHeader();
    frames.Write(Records.Encode(head));
    frames.Write(Records.Encode(new Trailer(digest)), final);
    return memory.ToArray();
}
var empty = new BackupManifest(1, stamp, 0, 0);
Reject(() => Verify(Authenticated(empty with { SchemaVersion = 2 }, "", true)), "unknown inner version");
Reject(() => Verify(Authenticated(empty, "", true)), "authenticated but wrong checksum");
Reject(() => Verify(Authenticated(empty, "", false)), "missing final marker");
Reject(() => (empty with { Activities = int.MaxValue, Measurements = 1 }).Validate(), "unbounded count");
Reject(() => Records.Decode<Activity>("{}"u8), "missing fields must not generate new IDs");
Reject(() => Records.Decode<Trailer>("""{"sha256":"a","sha256":"b"}"""u8), "duplicate structural field");
Reject(() => Records.Decode<Trailer>("""{"sha256":"a","extra":1}"""u8), "unknown structural field");
var inventory = new Inventory(manifest);
inventory.Add(run);
Reject(() => inventory.Add(run), "duplicate activity");
Reject(() => new Inventory(manifest).Add(new Activity { Date = day, Walking = new() }), "wrong nested owner");
foreach (string literal in new[] { "null", "true", "1e200000", "[]", "\"\\u0000\"" })
{
    using var original = JsonDocument.Parse(literal);
    var record = new Activity { Date = day, RawPayload = original };
    var decoded = Records.Decode<Activity>(Records.Encode(record));
    using var restored = decoded.RawPayload;
    Check(decoded.RawPayloadJson == literal, "exact scalar or array distinct from absent payload");
}

var folder = Directory.CreateTempSubdirectory("trazo-synthetic-");
try
{
    string path = Path.Combine(folder.FullName, "synthetic.trazo-backup");
    Task<BackupReport> Create(BackupManifest head, IAsyncEnumerable<Activity> items, CancellationToken token = default)
        => PortableBackup.CreateAsync(path, password, head, items, AsyncEnumerable.Empty<BodyMeasurement>(), token);

    async Task Failed<T>(Task action, string label) where T : Exception
    {
        try { await action; }
        catch (T) { Check(!folder.EnumerateFiles().Any(), label); return; }
        throw new Exception($"Expected failure: {label}");
    }

    await Failed<InvalidDataException>(Create(manifest, source.ToAsyncEnumerable()), "missing measurements, cleanup");
    await Failed<ArgumentException>(PortableBackup.CreateAsync(path, Array.Empty<byte>(), empty,
        AsyncEnumerable.Empty<Activity>(), AsyncEnumerable.Empty<BodyMeasurement>()), "empty password, cleanup");
    var oversizedItem = new Activity { Date = day, Notes = new string('a', EncryptedFrames.MaxRecordBytes) };
    await Failed<InvalidDataException>(Create(empty with { Activities = 1 }, new[] { oversizedItem }.ToAsyncEnumerable()),
        "oversized JSON rejected without publishing a truncated file");
    using var cts = new CancellationTokenSource();
    async IAsyncEnumerable<Activity> Interrupted()
    {
        yield return run;
        await Task.Yield();
        cts.Cancel();
        yield return walk;
    }
    await Failed<OperationCanceledException>(Create(manifest, Interrupted(), cts.Token), "cancel mid-write, cleanup");

    var noise = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1_600_000));
    using var largePayload = JsonDocument.Parse($"\"{noise}\"");
    var large = new Activity { Date = day, RawPayload = largePayload };
    var saved = await Create(empty with { Activities = 1 }, new[] { large }.ToAsyncEnumerable());
    using (var file = File.OpenRead(path))
    {
        Check(PortableBackup.Verify(file, password) == saved, "reopen verified file with >2 MB synthetic JSON");
        file.Position = 0;
        using var frames = new EncryptedFrames(file, password, writing: false);
        frames.Read(4096);
        var decoded = Records.Decode<Activity>(frames.Read(EncryptedFrames.MaxRecordBytes));
        using var doc = decoded.RawPayload;
        Check(decoded.RawPayloadJson == large.RawPayloadJson, "large payload unchanged");
    }
    bool refused = false;
    try { await Create(empty, AsyncEnumerable.Empty<Activity>()); }
    catch (IOException) { refused = true; }
    using (var original = File.OpenRead(path))
        Check(refused && PortableBackup.Verify(original, password) == saved, "existing backup unchanged");
    File.Delete(path);

    var emptyReport = await Create(empty, AsyncEnumerable.Empty<Activity>());
    Check(emptyReport.Manifest == empty, "valid empty archive with authenticated end");
    File.Delete(path);

    var many = Enumerable.Range(0, 10_000).Select(_ => new Activity { Date = day }).ToAsyncEnumerable();
    var result = await Create(empty with { Activities = 10_000 }, many);
    Check(result.Manifest.Activities == 10_000 && folder.EnumerateFiles().Count() == 1, "10,000 lazy records, verified before publication");
    File.Delete(path);
}
finally
{
    CryptographicOperations.ZeroMemory(password);
    folder.Delete();
}
Console.WriteLine($"Total {passed} synthetic backup checks");
