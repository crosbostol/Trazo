using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Progress.Api.Analytics;
using Progress.Api.Models;
using Progress.Api.Persistence;
using Trazo.Backup;
using Trazo.Backup.Export;

namespace Trazo.CosmosLocal;

// Only instantiated with containers created inside Emulator.RunAsync.
internal sealed class LocalReads(Container container) : ICosmosReads
{
    public async Task<ResponseMessage> QueryAsync(QueryDefinition query, QueryRequestOptions options,
        string? continuation, CancellationToken ct)
    {
        using var pages = container.GetItemQueryStreamIterator(query, continuation, options);
        return await pages.ReadNextAsync(ct);
    }

    public Task<ResponseMessage> ReadAsync(string id, PartitionKey partition, CancellationToken ct) =>
        container.ReadItemStreamAsync(id, partition, cancellationToken: ct);
}

internal static class RecoveryChecks
{
    private static void Require(bool ok, string scenario)
    {
        if (!ok) throw new InvalidDataException(scenario);
    }

    internal static async Task RunAsync(Emulator emulator, Database db, CancellationToken ct)
    {
        using var source = emulator.Store("records");
        using var target = emulator.Store("restored");
        using var exporter = emulator.ExportClient();
        var from = exporter.GetContainer(db.Id, "records");
        var when = DateTime.UtcNow.AddDays(-1);
        var day = DateOnly.FromDateTime(when);
        var range = new DateRange(day, day);
        var analytics = new CosmosAnalyticsSource(new CosmosAnalyticsFeed(source));
        var expected = new Dictionary<Guid, byte[]>();
        using var raw = JsonDocument.Parse("""{"n":9007199254740993,"x":1,"x":2,"text":"ñ\u0000","data":""" +
            JsonSerializer.Serialize(Convert.ToBase64String(RandomNumberGenerator.GetBytes(2_200_000))) + "}");
        // Tie every timestamp across both the 128-record export and 256-row analytics boundaries.
        var run = new Activity { Type = ActivityType.Running, RawPayload = raw };
        run.Running = new() { ActivityId = run.Id, DistanceKm = 1,
            Laps = [new() { ActivityId = run.Id, LapNumber = 1, DistanceKm = 1 }] };
        run.FitHash = new string('b', 64);
        run.FitArchive = new FitSeries(1, 60000, 60, [0, 60], [0, 100000], [0, 1000], [0, 20],
            [120, 130], [0, 128], [0, 120], [null, 0], [], [], [], null, null).Compress();
        var force = new Activity { Type = ActivityType.Strength };
        var exercise = new StrengthExercise { ActivityId = force.Id, ExerciseName = "Press", Order = 1 };
        exercise.Sets.Add(new() { StrengthExerciseId = exercise.Id, SetNumber = 1, WeightKg = 20, Reps = 10 });
        force.Exercises.Add(exercise);
        for (var i = 1; i <= 257; i++)
        {
            var activity = i switch
            {
                1 => run, 2 => force,
                _ => new Activity { Type = ActivityType.Other }
            };
            activity.CreatedAt = activity.UpdatedAt = when;
            activity.Date = day;
            activity.DurationSeconds = 60;
            expected.Add(activity.Id, Digest(activity));
            await source.CreateActivityAsync(activity, ct);
            if (i is 1 or 100 or 127 or 128 or 129 or 255 or 256 or 257)
            {
                var metrics = new Progress.Api.Analytics.ReadMetrics();
                var rows = await metrics.Collect(analytics.Activities(range, ct), 257, ct);
                Require(rows.Count == i && rows.Select(a => a.Id).ToHashSet().SetEquals(expected.Keys) &&
                    rows.All(a => a.HeartRate == null) && (i <= 256 || metrics.Pages >= 2), "analytics pages");
                var inventory = await SourceInventory.LoadAsync(Session(from), ct);
                Require(inventory.Activities.Count == i && inventory.Measurements.Count == 1, "inventory");
            }
        }
        var sets = await new Progress.Api.Analytics.ReadMetrics().Collect(analytics.Strength(range, ct), 10, ct);
        Require(sets.Count == 1, "strength join");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try
            {
                await foreach (var _ in analytics.Activities(range, cancelled.Token)) { }
                throw new InvalidDataException("Expected cancellation.");
            }
            catch (OperationCanceledException) { }
        }
        var body = (await source.ListBodyAsync(ct)).Single();
        Require((await source.QueryPartitionAsync<string>(CosmosRecordStore.KeyOwnerId,
            "SELECT VALUE c.id FROM c WHERE c.documentType = 'dataProtectionKey'", ct: ct)).Count > 0 &&
            await source.ReadBytesAsync(run.Id.ToString(), CosmosRecordStore.KeyOwnerId, ct) == null, "partition");
        Console.WriteLine("PASS SDK projections, null metrics, two joins, pagination, cancellation and partition isolation");

        var folder = Directory.CreateTempSubdirectory("trazo-synthetic-");
        var file = Path.Combine(folder.FullName, "generated.trazo-backup");
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            var session = Session(from);
            var report = await new CosmosExporter(session).ExportAsync(file, key, ct);
            Require(report.Manifest is { Activities: 257, Measurements: 1 } && session.Metrics.Pages >= 6, "export");

            // Stage all records privately. Verify the trailer twice before the first destination write.
            var items = new List<Activity>();
            var bodies = new List<BodyMeasurement>();
            try
            {
                using var input = File.OpenRead(file);
                var verified = PortableBackup.ReplayVerified(input, key, item =>
                {
                    item.RawPayload = item.RawPayloadJson is string json ? JsonDocument.Parse(json) : null;
                    items.Add(item);
                }, bodies.Add, ct);
                Require(verified == report && items.Count == expected.Count &&
                    items.All(a => Digest(a).SequenceEqual(expected[a.Id])) &&
                    Digest(bodies.Single()).SequenceEqual(Digest(body)), "archive contents");
                var destination = (await db.CreateContainerAsync(Emulator.Schema("restored"), 400, cancellationToken: ct)).Container;
                await RequireEmpty(destination, ct);
                foreach (var a in items) await target.CreateActivityAsync(a, ct);
                await target.CreateBodyAsync(bodies.Single(), ct);
                try { await RequireEmpty(destination, ct); throw new Exception("Occupied target accepted."); }
                catch (InvalidOperationException ex) when (ex.Message == "Target occupied.") { }
                var projected = await new Progress.Api.Analytics.ReadMetrics().Collect(
                    new CosmosAnalyticsSource(new CosmosAnalyticsFeed(target)).Activities(range, ct), 257, ct);
                Require(projected.Single(x => x.Id == run.Id) is { HasFit: true, FitMetrics.Samples: 2 },
                    "restore regenerates FIT summary");
                Require((await target.ListActivityIdsAsync(ct)).ToHashSet().SetEquals(expected.Keys), "restored ids");
                foreach (var (id, hash) in expected)
                {
                    var restored = await target.ReadActivityAsync(id, ct) ?? throw new InvalidDataException("Missing root.");
                    using var payload = restored.RawPayload;
                    if (restored.FitHash is string fitHash)
                    {
                        var detail = await target.ReadBytesAsync(FitDocument.Key(fitHash), CosmosRecordStore.OwnerId, ct);
                        restored.FitArchive = JsonSerializer.Deserialize<FitDocument>(detail!, CosmosActivityCodec.JsonOptions)!
                            .Verify(id, fitHash);
                    }
                    Require(Digest(restored).SequenceEqual(hash), "exact readback");
                }
                Require(Digest((await target.ListBodyAsync(ct)).Single()).SequenceEqual(Digest(body)), "measurement");
                Require((await target.QueryPartitionAsync<string>(CosmosRecordStore.KeyOwnerId,
                    "SELECT VALUE c.id FROM c", ct: ct)).Count == 0, "key exclusion");
            }
            finally { foreach (var item in items) item.RawPayload?.Dispose(); }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            File.Delete(file);
            folder.Delete();
        }
        Console.WriteLine("PASS encrypted synthetic export and exact restore into a fresh container (257 + 1)");

        var changed = await SourceInventory.LoadAsync(Session(from), ct);
        var chunk = CosmosActivityCodec.Encode(run).Chunks.First();
        await db.GetContainer("records").DeleteItemAsync<object>(chunk.Id,
            new PartitionKey(CosmosRecordStore.OwnerId), cancellationToken: ct);
        try { await changed.ValidateAsync(Session(from), ct); throw new Exception("Changed inventory accepted."); }
        catch (InvalidDataException) { }
        try { await source.ReadActivityAsync(run.Id, ct); throw new Exception("Missing fragment accepted."); }
        catch (InvalidDataException) { }
        using var intact = (await target.ReadActivityAsync(run.Id, ct))!.RawPayload;
        Require(intact?.RootElement.GetRawText() == raw.RootElement.GetRawText(), "independent restore");
        Console.WriteLine("PASS changed inventory and missing fragment rejected, recovered >2 MB payload intact");
    }

    internal static async Task ScaleAsync(Emulator emulator, CancellationToken ct)
    {
        using var store = emulator.Store("restored");
        var analytics = new CosmosAnalyticsSource(new CosmosAnalyticsFeed(store));
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2);
        var ids = (await store.ListActivityIdsAsync(ct)).ToHashSet();
        Require(ids.Count == 257, "starting size");
        foreach (var total in new[] { 1_000, 10_000 })
        {
            var extra = Enumerable.Range(0, total - ids.Count).Select(i => new Activity
            {
                Date = day.AddDays(-(i % 350)), DurationSeconds = 1200, Type = ActivityType.Other
            }).ToArray();
            // Pace fixture creation at the local container's capacity. This is
            // a pagination test, not a parallel load test or an RU benchmark.
            foreach (var batch in extra.Chunk(20))
            {
                await Task.Delay(600, ct);
                foreach (var activity in batch)
                    await store.CreateActivityAsync(activity, ct);
            }
            ids.UnionWith(extra.Select(a => a.Id));
            var metrics = new Progress.Api.Analytics.ReadMetrics();
            var rows = await metrics.Collect(analytics.Activities(new DateRange(day.AddDays(-350), day.AddDays(2)), ct),
                AnalyticsOptions.MaxSessions, ct);
            Require(rows.Count == total && ids.SetEquals(rows.Select(a => a.Id)), "scale inventory");
            Console.WriteLine($"PASS {total} activities, {metrics.Pages} analytics pages");
        }
    }

    private static ReadSession Session(Container container) => new(new LocalReads(container));

    private static byte[] Digest<T>(T record) => SHA256.HashData(Records.Encode(record));

    private static async Task RequireEmpty(Container container, CancellationToken ct)
    {
        using var query = container.GetItemQueryIterator<int>("SELECT VALUE COUNT(1) FROM c");
        var total = 0;
        while (query.HasMoreResults) total += (await query.ReadNextAsync(ct)).Sum();
        if (total != 0) throw new InvalidOperationException("Target occupied.");
    }
}
