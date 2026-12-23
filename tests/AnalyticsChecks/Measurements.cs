using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Progress.Api.Analytics;
using Progress.Api.Models;

internal static class Measurements
{
    // Single-threaded calculation and JSON serialization on already projected rows.
    // No database, transport, HTTP middleware, JIT warmup or history generation in timing.
    public static void Run(DateOnly today)
    {
        // A complete year with a stable trend exercises every leave-one-week-out check.
        var year = Enumerable.Range(0, 52).Select(i => (today.AddDays(i * 7), 300d + i % 5 - i)).ToArray();
        for (var i = 0; i < 3; i++) Statistics.TheilSen(year);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var trend = Statistics.TheilSen(year);
        var allocatedForTrend = GC.GetAllocatedBytesForCurrentThread() - before;
        if (trend is not { Stable: true, Value: < 0 }) throw new Exception("unexpected annual trend");
        Console.WriteLine($"Annual trend,52 weeks,allocated_bytes={allocatedForTrend}");

        var options = new AnalyticsOptions();
        var period = AnalysisPeriod.Create(null, null, today, options)!;
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        json.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        Console.WriteLine("Scenario,stored,projected,selected,median_ms,median_allocated_bytes,response_bytes");
        foreach (var dense in new[] { false, true })
        foreach (var count in new[] { 100, 1000, 10000 })
        {
            // One sport mix repeated every five observations. In the stress case
            // all records belong to the selected 84 days, including same-day ties.
            var history = Enumerable.Range(0, count).Select(i =>
            {
                var run = i % 5 < 3;
                var pace = 350 + i % 20;
                return new ActivityRow
                {
                    Id = new Guid(i, 0, 0, new byte[8]),
                    Date = today.AddDays(dense ? -(i % 84) : -(i * 7 / 5)),
                    Type = run ? ActivityType.Running : i % 5 == 3 ? ActivityType.Strength : ActivityType.Walking,
                    DurationSeconds = run ? 5 * pace : 2400, Energy = i % 5 + 1, Rpe = i % 3 + 3, Mood = i % 4 + 1,
                    DistanceKm = run ? 5 : i % 5 == 4 ? 3 : null, Pace = run ? pace : null,
                    RunningSeconds = run ? pace * 5 : null, WalkingSeconds = run ? 0 : null,
                    TrainingLoad = run ? 30 + i % 10 : null, HeartRate = run ? 140 + i % 10 : null,
                    Power = run ? 200 + i % 11 : null, Stride = run ? 1.1 : null, Cadence = run ? 164 : null,
                    Ascent = run ? 10 + i % 12 : null
                };
            });
            var rows = history.Where(r => r.Date >= period.ContextFrom).ToArray();
            int Compute()
            {
                var report = AnalysisEngine.Calculate(new(period, options, rows, default));
                if (report.Totals.Sessions != (dense ? count : 60) || rows.Length != (dense ? count : 65))
                    throw new Exception("unexpected measurement window");
                return JsonSerializer.SerializeToUtf8Bytes(report, json).Length;
            }
            for (var i = 0; i < 3; i++) Compute();
            var ms = new double[9];
            var bytes = new double[9];
            var size = 0;
            for (var i = 0; i < ms.Length; i++)
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                var start = Stopwatch.GetTimestamp();
                size = Compute();
                ms[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                bytes[i] = GC.GetAllocatedBytesForCurrentThread() - allocated;
            }
            var scenario = dense ? "concentrated" : "5/week";
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{scenario},{count},{rows.Length},{(dense ? count : 60)},{Statistics.Median(ms):F2},{Statistics.Median(bytes):F0},{size}"));
        }
    }
}
