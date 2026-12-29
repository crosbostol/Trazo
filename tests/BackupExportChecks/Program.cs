using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using Progress.Api.Models;
using Progress.Api.Persistence;
using Trazo.Backup;
using Trazo.Backup.Export;
using static FakeReads;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception("FAIL " + name);
    Console.WriteLine($"PASS {++passed} {name}");
}

async Task Reject<T>(Func<Task> operation, string name) where T : Exception
{
    try { await operation(); }
    catch (T) { Check(true, name); return; }
    throw new Exception("Expected rejection: " + name);
}

Check(CosmosReads.Endpoint("https://synthetic.documents.azure.com").Scheme == "https" &&
    CosmosReads.Options() is { MaxRetryAttemptsOnRateLimitedRequests: 0, ConnectionMode: ConnectionMode.Gateway },
    "HTTPS only, explicit retry policy");
foreach (string bad in new[] { "http://synthetic.documents.azure.com", "https://example.org",
    "https://example.documents.azure.com:8443", "https://a.documents.azure.com/?key=invalid",
    "https://user@a.documents.azure.com", "https://example.documents.azure.com/other" })
    await Reject<ArgumentException>(() => Task.FromResult(CosmosReads.Endpoint(bad)), "endpoint rejected");

var fake = new FakeReads();
fake.Query = _ => fake.Continuations.Count == 1
    ? Reply(status: HttpStatusCode.TooManyRequests, charge: 0.5, retryMs: 525)
    : Reply("{}"u8.ToArray(), "next", charge: 4);
fake.Read = _ => Reply("[]"u8.ToArray(), charge: 1.2);
var session = fake.Session();
var page = await session.InventoryAsync("same", default);
await session.ItemAsync("example", default);
Check(page.Continuation == "next" && fake.Continuations.SequenceEqual(["same", "same"]) &&
    session.Metrics is { Attempts: 3, Throttled: 1, Retries: 1, RequestUnits: 5.7, Pages: 1, Items: 1, Bytes: 4 },
    "retry same token and account for empty pages, charge and bytes");
Check(fake.Waits.Select(t => t.TotalMilliseconds).SequenceEqual([525d, 100d, 30d]), "retry-after and 40 RU/s pacing");

fake.Read = _ => Reply(status: HttpStatusCode.TooManyRequests);
session = fake.Session();
await Reject<IOException>(() => session.ItemAsync("example", default), "bounded retries");
Check(session.Metrics is { Attempts: 4, Throttled: 4, Retries: 3 }, "including exhausted 429s");
fake.Read = _ => Reply(status: HttpStatusCode.Forbidden);
session = fake.Session();
await Reject<IOException>(() => session.ItemAsync("example", default), "forbidden");
Check(session.Metrics.Retries == 0, "no retry on permission errors");
fake.Read = _ => Reply(status: HttpStatusCode.ServiceUnavailable, retryMs: 31000);
await Reject<IOException>(() => fake.Session().ItemAsync("example", default), "never retry before long retry-after");
fake.Read = _ => Reply(new byte[4 * 1024 * 1024 + 1]);
session = fake.Session();
await Reject<InvalidDataException>(() => session.ItemAsync("example", default), "bounded response");
Check(session.Metrics is { RequestUnits: 1, Items: 0, Bytes: > 0 }, "charge retained for rejected response");
using var cancellation = new CancellationTokenSource();
fake.Read = _ => Reply(status: HttpStatusCode.RequestTimeout);
session = new(fake, (_, token) => { cancellation.Cancel(); return Task.FromCanceled(token); });
await Reject<OperationCanceledException>(() => session.ItemAsync("example", cancellation.Token), "cancel during backoff");
Check(session.Metrics.Attempts == 1, "no request after cancellation");

var day = new DateOnly(2026, 1, 1);
using var raw = JsonDocument.Parse("""{  "dup":1, "dup":2,"big":9007199254740993,"x":1e200000,"s":"ñ🚴\u0000" }""");
var run = new Activity { Date = day, Type = ActivityType.Running, RawPayload = raw, Notes = "synthetic" };
run.Running = new() { ActivityId = run.Id, Laps = [new() { ActivityId = run.Id, LapNumber = 1 }] };
var strength = new Activity { Date = day, Type = ActivityType.Strength };
var exercise = new StrengthExercise { ActivityId = strength.Id, ExerciseName = "test" };
exercise.Sets.Add(new() { StrengthExerciseId = exercise.Id, SetNumber = 1, Reps = 8 });
strength.Exercises.Add(exercise);
var measure = new BodyMeasurement { Date = day, WeightKg = 70.75, Notes = "medición sintética" };
var noise = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1_600_000));
using var large = JsonDocument.Parse($"\"{noise}\"");
var walk = new Activity { Date = day, Type = ActivityType.Walking, RawPayload = large };
walk.Walking = new() { ActivityId = walk.Id, Steps = 700 };
var password = RandomNumberGenerator.GetBytes(32);
var folder = Directory.CreateTempSubdirectory("trazo-export-synthetic-");
string path = Path.Combine(folder.FullName, "export.trazo-backup");

try
{
    foreach (bool legacy in new[] { false, true })
    {
        var store = new SyntheticStore();
        store.Add(run);
        store.Add(measure);
        store.Add(strength);
        store.Add(walk, legacy);
        var orphan = "payload-" + new string('0', 64) + "-000000";
        store.Add(new JsonObject { ["id"] = orphan, ["ownerId"] = "personal", ["documentType"] = "payloadChunk" });
        store.BeforeFinalScan = () =>
        {
            Check(!File.Exists(path) && folder.EnumerateFiles("*.partial").Count() == 1, "sealed file not yet published");
            store.Index.Reverse();
        };
        session = store.Reads.Session();
        var result = await new CosmosExporter(session).ExportAsync(path, password);
        Check(result.Manifest is { Activities: 3, Measurements: 1 } && store.Scans == 2 &&
            session.Metrics.Pages >= 6 && session.Metrics.Items == store.Items.Count - 1 &&
            !store.Reads.ReadIds.Contains(orphan), "two projected scans with empty pages, no orphan data read");
        using (var file = File.OpenRead(path))
            Check(PortableBackup.Verify(file, password) == result, "portable verification");
        File.Delete(path);
        var expected = await PortableBackup.CreateAsync(path, password, result.Manifest,
            new[] { run, strength, walk }.ToAsyncEnumerable(), new[] { measure }.ToAsyncEnumerable());
        Check(expected == result, $"identical logical digest with >2 MB, inline and absent payloads, legacy={legacy}");
        File.Delete(path);
    }

    async Task Invalid(Action<SyntheticStore> mutate, string name, bool addRun = true)
    {
        var store = new SyntheticStore();
        if (addRun) store.Add(run);
        mutate(store);
        await Reject<InvalidDataException>(() => new CosmosExporter(store.Reads.Session()).ExportAsync(path, password), name);
        if (folder.EnumerateFiles().Any()) throw new Exception("File left after " + name);
    }

    var fitRun = new Activity { Date = day, DurationSeconds = 2, Type = ActivityType.Running,
        FitHash = new string('a', 64), Commune = "Comuna de prueba" };
    fitRun.Running = new() { ActivityId = fitRun.Id };
    var series = new FitSeries(1, 2000, 2, [0, 1], [0, 10], [0, 100], [1, 2], [126, null],
        [0, 128], [0, 200], [null, 1], [], [], [], null, null);
    fitRun.FitArchive = series.Compress();
    var detail = FitDocument.Create(fitRun.Id, fitRun.FitHash, fitRun.FitArchive);
    JsonObject FitRow() => JsonSerializer.SerializeToNode(detail, CosmosActivityCodec.JsonOptions)!.AsObject();
    var fitStore = new SyntheticStore();
    fitStore.Add(fitRun);
    fitStore.Add(FitRow());
    var fitResult = await new CosmosExporter(fitStore.Reads.Session()).ExportAsync(path, password);
    File.Delete(path);
    var fitExpected = await PortableBackup.CreateAsync(path, password, fitResult.Manifest,
        new[] { fitRun }.ToAsyncEnumerable(), Array.Empty<BodyMeasurement>().ToAsyncEnumerable());
    Check(fitExpected == fitResult, "FIT detail preserved without GPS or raw file");
    File.Delete(path);
    await Invalid(s =>
    {
        s.Add(fitRun)["fitMetrics"] = new JsonObject { ["version"] = 1, ["longestSeconds"] = 300 };
        s.Add(FitRow());
    }, "irreproducible FIT metrics", false);
    await Invalid(s => s.Items.Values.First()["fitMetrics"] = new JsonObject(), "metrics without FIT");
    await Invalid(s => s.Add(FitRow()), "orphan FIT");
    await Invalid(s => s.Add(fitRun), "missing FIT", false);
    await Invalid(s => { s.Add(fitRun); var bad = FitRow(); bad["data"] = "invalid"; s.Add(bad); }, "damaged FIT", false);
    await Invalid(s => s.Index[0]["ownerId"] = "system:dataprotection", "foreign partition inventory");
    await Invalid(s => s.Index[0]["documentType"] = "dataProtectionKey", "unknown data type");
    await Invalid(s => s.Index[0].Remove("_etag"), "missing ETag");
    await Invalid(s => s.Index.Add(s.Index[0]), "duplicate inventory ID");
    await Invalid(s => s.Add(new BodyMeasurement { Id = run.Id, Date = day }), "logical ID collision");
    await Invalid(s => s.RepeatToken = true, "pagination loop");
    await Invalid(s => s.Reads.Query = _ => Reply("""{"Documents":[],"_count":1}"""u8.ToArray()),
        "truncated inventory page");
    await Invalid(s => s.Items.Clear(), "point read 404");
    await Invalid(s => s.Items.Values.First()["_etag"] = "changed", "ETag changed on point read");
    await Invalid(s => s.Items.Values.First()["ownerId"] = "other", "point read outside owner");
    await Invalid(s => s.Items.Values.First()["schemaVersion"] = 2, "unknown document version");
    await Invalid(s => s.Items.Values.First().Remove("createdAt"), "do not generate timestamps");
    await Invalid(s => s.Items.Values.First().Remove("rawPayloadJson"), "missing raw field");
    await Invalid(s => s.Items.Values.First()["rawPayloadJson"] = "{", "malformed inline payload");
    await Invalid(s => s.Items.Values.First()["newMetric"] = 5, "unmapped metric");
    await Invalid(s => s.Add(strength)["exercises"]![0]!["sets"]![0]!.AsObject().Remove("id"), "do not generate set ID", false);
    await Invalid(s => s.Add(measure)["measurementId"] = Guid.NewGuid(), "measurement identity mismatch", false);
    await Invalid(s => s.BeforeFinalScan = () => s.Add(measure), "insert during export");
    await Invalid(s => s.BeforeFinalScan = () => s.Index.Clear(), "delete during export");
    await Invalid(s => s.BeforeFinalScan = () => s.Index[0]["_etag"] = "new", "update without measurements");
    await Invalid(s => s.BeforeFinalScan = () => s.Index.Add(s.Index[0]), "final scan duplicates");
    await Invalid(s => { s.Add(walk); s.Index.RemoveAt(0); }, "missing fragment in inventory", false);
    await Invalid(s => { s.Add(walk); s.Items.Remove(s.Items.Keys.First()); }, "fragment 404", false);
    await Invalid(s => { s.Add(walk); s.Items.Values.First()["number"] = 3; }, "misnumbered fragment", false);
    await Invalid(s =>
    {
        s.Add(walk);
        var first = s.Items.Values.First();
        var bytes = Convert.FromBase64String(first["data"]!.GetValue<string>());
        bytes[32] ^= 1;
        first["data"] = Convert.ToBase64String(bytes);
    }, "corrupt compressed bytes", false);
    await Invalid(s => s.Add(walk)["payloadReference"]!["byteLength"] = int.MaxValue, "unbounded decompression", false);
    await Invalid(s => s.Add(walk)["payloadReference"]!["generation"] = Guid.NewGuid().ToString("N"), "foreign generation", false);
    await Invalid(s => s.Add(walk)["rawPayloadJson"] = "null", "inline and fragmented simultaneously", false);
    await Invalid(s => { s.Add(walk); s.BeforeFinalScan = () => s.Index[0]["_etag"] = "changed"; },
        "fragment changed after verification", false);

    var cancelStore = new SyntheticStore();
    cancelStore.Add(measure);
    using var cts = new CancellationTokenSource();
    cancelStore.BeforeFinalScan = cts.Cancel;
    await Reject<OperationCanceledException>(() => new CosmosExporter(cancelStore.Reads.Session())
        .ExportAsync(path, password, cts.Token), "cancel during final scan");
    Check(!folder.EnumerateFiles().Any(), "no partial file or published file on cancellation");
    var empty = new SyntheticStore();
    var emptyReport = await new CosmosExporter(empty.Reads.Session()).ExportAsync(path, password);
    Check(emptyReport.Manifest is { Activities: 0, Measurements: 0 } && empty.Scans == 2, "empty source verified twice");
    var unused = new FakeReads();
    await Reject<IOException>(() => new CosmosExporter(unused.Session()).ExportAsync(path, password),
        "reject existing destination before reading");
    string[] argsOnly = ["--endpoint", "https://synthetic.documents.azure.com", "--output", path];
    Check(!ExportCommand.TryParse(argsOnly, out _, out _), "CLI refuses existing destination");
    File.Delete(path);

    Check(ExportCommand.TryParse(argsOnly, out _, out _) &&
        !ExportCommand.TryParse([.. argsOnly, "--password", "example"], out _, out _) &&
        !ExportCommand.TryParse([.. argsOnly, "--owner", "other"], out _, out _) &&
        !ExportCommand.TryParse(["--connection-string", "example", "--output", path], out _, out _),
        "CLI accepts only endpoint and new file");
    var log = new StringWriter();
    ConsoleKeyInfo[] Keys(string value) => value.Select(c => new ConsoleKeyInfo(c,
        c switch { '\r' => ConsoleKey.Enter, '\b' => ConsoleKey.Backspace, _ => ConsoleKey.A },
        false, false, false)).ToArray();
    const string text = " sintética-🚴-solo-prueba ";
    var keys = new Queue<ConsoleKeyInfo>(Keys(text + "x\b\r" + text + "\r"));
    var confirmed = ExportCommand.ConfirmPassphrase(keys.Dequeue, log);
    Check(System.Text.Encoding.UTF8.GetString(confirmed) == text && !log.ToString().Contains("sintética"),
        "UTF-8, backspace, whitespace preserved, no echo");
    CryptographicOperations.ZeroMemory(confirmed);
    keys = new Queue<ConsoleKeyInfo>(Keys(text + "\r" + text + "x\r"));
    await Reject<ArgumentException>(() => Task.FromResult(ExportCommand.ConfirmPassphrase(keys.Dequeue, log)),
        "confirmation mismatch");
    keys = new Queue<ConsoleKeyInfo>(Keys("short\r"));
    await Reject<ArgumentException>(() => Task.FromResult(ExportCommand.ConfirmPassphrase(keys.Dequeue, log)),
        "short passphrase rejected");

    var hostileError = new FakeReads
    {
        Query = _ => throw new CosmosException("private-token", HttpStatusCode.Forbidden, 0, "synthetic-id", 1.25)
    };
    Check(await ExportCommand.RunAsync(hostileError.Session(), path, password, log, default) == 1 &&
        !log.ToString().Contains("private-token") && !log.ToString().Contains("synthetic-id") &&
        log.ToString().Contains("RU 1.25") && !File.Exists(path), "SDK failure redacted with charge reported");

    var scale = new SyntheticStore { PageSize = 128 };
    for (int i = 0; i < 10_000; i++) scale.Add(new Activity { Date = day, Notes = "private-synthetic-note" });
    session = scale.Reads.Session();
    log = new StringWriter();
    int status = await ExportCommand.RunAsync(session, path, password, log, default);
    Check(status == 0 && session.Metrics is { Pages: 160, Items: 10_000, Attempts: 10_160, Retries: 0 } &&
        scale.Reads.ReadIds.Distinct().Count() == 10_000 && log.ToString().Contains("Actividades 10000") &&
        !log.ToString().Contains("private-synthetic-note") && !log.ToString().Contains(scale.Reads.ReadIds.First()) &&
        !log.ToString().Contains(path), "10,000 activities, one point read each, aggregate output only");
    File.Delete(path);
}
finally
{
    CryptographicOperations.ZeroMemory(password);
    folder.Delete();
}
Console.WriteLine($"Total {passed} synthetic export checks");
