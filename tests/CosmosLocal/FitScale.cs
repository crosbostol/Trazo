using Process = System.Diagnostics.Process;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using Progress.Api.Analytics;
using Progress.Api.Models;
using Progress.Api.Persistence;

namespace Trazo.CosmosLocal;

// Only the disposable, loopback-only database opened by Emulator.RunAsync.
internal static class FitScale
{
    private static readonly PartitionKey Owner = new(CosmosRecordStore.OwnerId);
    private static readonly JsonSerializerOptions Json = CosmosActivityCodec.JsonOptions;
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly TransactionalBatchItemRequestOptions Write = new() { EnableContentResponseOnWrite = false };

    private static FitSeries Example()
    {
        var t = Enumerable.Range(0, 2701).ToArray();
        int?[] Column(Func<int,int> value) => t.Select(i => (int?)value(i)).ToArray();
        var rng = new Random(42);
        return new(1, 2700000, 2700, t, Column(i => i * 270), Column(i => 2700 + rng.Next(-300,300)),
            Column(i => 5400 + rng.Next(10)), Column(i => 146 + rng.Next(20)), Column(i => 20000 + rng.Next(400)),
            Column(i => 200 + rng.Next(100)), Column(i => 0), [new(0, 2700, "run", 2700000)],
            Enumerable.Range(1, 5).Select(i => new FitLap(i*300, i*300+60, 60000, 20000+i*100,
                150, 160, 230, 1, "interval")).ToArray(), [],
            new([100,120,140,160,180], [0,0,1900000,800000,0], 0), null);
    }

    public static async Task Run(Database db, CancellationToken ct)
    {
        var sample = Example();
        var compressed = sample.Compress();
        foreach (var after in new[] { false, true })
        {
            var mode = after ? "with" : "before";
            var schema = Emulator.Schema(mode);
            var c = (await db.CreateContainerAsync(schema, 10000, cancellationToken: ct)).Container;
            var policy = (await c.ReadContainerAsync(cancellationToken: ct)).Resource.IndexingPolicy;
            if (!policy.ExcludedPaths.Any(p => p.Path == "/data/?") ||
                !policy.ExcludedPaths.Any(p => p.Path == "/rawPayloadJson/?")) throw new InvalidDataException();
            var root = new Activity { Type = ActivityType.Running, DurationSeconds = 2700, Date = Today,
                FitHash = new string('a', 64), Running = new() { AverageHeartRate = 150, DistanceKm = 7.29,
                    TotalDurationSeconds = 2700, AveragePaceSecondsPerKm = 370, TotalAscentMeters = 10 }};
            root.Running.ActivityId = root.Id;
            var bytes = CosmosActivityCodec.Encode(root).DocumentBytes;
            if (after) bytes = CosmosRecordStore.WithMetrics(JsonNode.Parse(bytes)!.AsObject(), sample);
            var detail = FitDocument.Create(root.Id, root.FitHash, compressed);
            var detailBytes = JsonSerializer.SerializeToUtf8Bytes(detail, Json);
            using var a = new MemoryStream(bytes);
            using var b = new MemoryStream(detailBytes);
            using var write = await c.CreateTransactionalBatch(Owner).CreateItemStream(a, Write)
                .CreateItemStream(b, Write).ExecuteAsync(ct);
            if (!write.IsSuccessStatusCode) throw new InvalidOperationException(write.StatusCode.ToString());
            using var read = await c.ReadItemStreamAsync(detail.Id, Owner, cancellationToken: ct);
            read.EnsureSuccessStatusCode();
            Console.WriteLine(FormattableString.Invariant($"PASS {mode} excluded=data,rawPayloadJson summary={bytes.Length} detail={detailBytes.Length} batchRU={write.RequestCharge} pointRU={read.Headers.RequestCharge}"));
            // Additional rows are summary-only replicas. The filter must not request details.
            var template = JsonNode.Parse(bytes)!.AsObject();
            var count = 1;
            foreach (var target in new[] { 100, 1000, 10000 })
            {
                while (count < target)
                {
                    var batch = c.CreateTransactionalBatch(Owner);
                    var chunk = Math.Min(40, target - count);
                    var streams = new List<MemoryStream>();
                    for (var j = 0; j < chunk; j++)
                    {
                        var id = Guid.NewGuid();
                        template["id"] = id;
                        template["running"]!["activityId"] = id;
                        template["fitHash"] = count.ToString("x64");
                        template["date"] = Today.AddDays(-(count++ % 84)).ToString("yyyy-MM-dd");
                        var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(template, Json));
                        streams.Add(stream);
                        batch.CreateItemStream(stream, Write);
                    }
                    using var result = await batch.ExecuteAsync(ct);
                    foreach (var stream in streams) stream.Dispose();
                    if (!result.IsSuccessStatusCode) throw new InvalidOperationException(result.StatusCode.ToString());
                }
                await Measure(c, mode, target, ct);
            }
        }
    }

    private static async Task Measure(Container c, string mode, int count, CancellationToken ct)
    {
        var period = AnalysisPeriod.Create(null, null, Today, new())!;
        var sql = CosmosAnalyticsSource.ActivitySql;
        if (mode == "before") sql = sql[..sql.IndexOf(",", sql.IndexOf("AS recoveryHeartRate", StringComparison.Ordinal), StringComparison.Ordinal)]
            + " " + sql[sql.IndexOf("FROM c", StringComparison.Ordinal)..];
        var query = new QueryDefinition(sql).WithParameter("@from", period.ContextFrom.ToString("yyyy-MM-dd"))
            .WithParameter("@to", Today.ToString("yyyy-MM-dd"));
        using var iterator = c.GetItemQueryStreamIterator(query, requestOptions: new QueryRequestOptions
            { PartitionKey = Owner, MaxItemCount = AnalyticsOptions.PageSize });
        var rows = new List<ActivityRow>();
        double charge = 0;
        int bytes = 0, pages = 0;
        while (iterator.HasMoreResults)
        {
            using var page = await iterator.ReadNextAsync(ct);
            page.EnsureSuccessStatusCode();
            pages++;
            charge += page.Headers.RequestCharge;
            using var stream = new MemoryStream();
            await page.Content.CopyToAsync(stream, ct);
            bytes += checked((int)stream.Length);
            using var json = JsonDocument.Parse(stream.ToArray());
            foreach (var row in json.RootElement.GetProperty("Documents").EnumerateArray())
            {
                if (row.TryGetProperty("data", out _) || row.TryGetProperty("rawPayloadJson", out _))
                    throw new InvalidDataException();
                rows.Add(row.Deserialize<ActivityRow>(Json)!);
            }
        }
        if (rows.Count != count || rows.Any(r => (r.FitMetrics != null) != (mode == "with")))
            throw new InvalidDataException();
        int Compute() => JsonSerializer.SerializeToUtf8Bytes(AnalysisEngine.Calculate(new(period, new(), rows, ct)), Json).Length;
        int size = Compute();
        using var process = Process.GetCurrentProcess();
        var cpu = process.TotalProcessorTime;
        long start = GC.GetAllocatedBytesForCurrentThread();
        const int repetitions = 5;
        for (int i = 0; i < repetitions; i++) Compute();
        var allocated = (GC.GetAllocatedBytesForCurrentThread() - start) / repetitions;
        process.Refresh();
        var ms = (process.TotalProcessorTime - cpu).TotalMilliseconds / repetitions;
        Console.WriteLine(FormattableString.Invariant($"PASS {mode} {count} pages={pages} RU={charge:F2} body={bytes} cpuMs={ms:F2} allocated={allocated} report={size}"));
    }
}
