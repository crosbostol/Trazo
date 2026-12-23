using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.EntityFrameworkCore;
using Progress.Api.Analytics;
using Progress.Api.Data;
using Progress.Api.Models;
using Progress.Api.Persistence;

internal static class ProjectionChecks
{
    public static async Task Run(Action<bool, string> check, DateOnly today)
    {
        var range = new DateRange(today.AddDays(-7), today);
        await using var db = new ProgressDbContext(new DbContextOptionsBuilder<ProgressDbContext>()
            .UseSqlServer("Server=localhost;Database=projection_only;Integrated Security=true").Options);
        var sql = SqlAnalyticsSource.ActivityQuery(db.Activities, range, new() { Date = today, Id = Guid.NewGuid() })
            .ToQueryString();
        var strengthSql = SqlAnalyticsSource.StrengthQuery(db.Activities, range,
            new() { Date = today, SetId = Guid.NewGuid() }).ToQueryString();
        foreach (var text in new[] { sql, strengthSql })
        {
            check(Thin(text) && text.Contains("TOP(") && text.Contains("ORDER BY") && text.Contains(" > ") &&
                text.Contains("Date") && text.Contains("cursor"), "EF bounded keyset translation");
        }
        check(!sql.Contains("Strength") && !strengthSql.Contains("Running") && strengthSql.Contains("WeightKg"),
            "strength projection isolated");

        var records = Enumerable.Range(0, 530).Select(i => new Activity
        {
            Date = today.AddDays(-i % 4), Type = ActivityType.Running, DurationSeconds = 1850, Energy = 4,
            Notes = "ignored", Rpe = 4, Running = new() { DistanceKm = 5, AverageHeartRate = 140,
                AveragePaceSecondsPerKm = 370, Laps = [new() { LapNumber = 1 }] }
        }).ToList();
        var lift = new Activity { Date = today, Type = ActivityType.Strength, DurationSeconds = 300,
            Exercises = [new() { ExerciseName = "A", Sets = Enumerable.Range(1, 260)
                .Select(i => new StrengthSet { Reps = 4, WeightKg = 5, SetNumber = i }).ToList() }] };
        records.AddRange([lift, new() { Date = today, Type = ActivityType.Walking },
            new() { Date = today, Type = ActivityType.Walking, Walking = new() { DistanceKm = 2, TrainingLoad = 8 } },
            new() { Date = today.AddDays(-8) }, new() { Date = today.AddDays(1) }]);
        List<T> Collect<T>(Func<T?, IQueryable<T>> query) where T : class
        {
            List<T> rows = [];
            while (true)
            {
                var page = query(rows.LastOrDefault()).ToList();
                rows.AddRange(page);
                if (page.Count < AnalyticsOptions.PageSize) return rows;
            }
        }
        var activities = Collect<ActivityRow>(cursor => SqlAnalyticsSource.ActivityQuery(records.AsQueryable(), range, cursor));
        var sets = Collect<StrengthRow>(cursor => SqlAnalyticsSource.StrengthQuery(records.AsQueryable(), range, cursor));
        check(activities.Count == 533 && activities.DistinctBy(x => x.Id).Count() == 533 &&
              activities.Count(x => x.Type == ActivityType.Walking && x.DistanceKm == null) == 1 &&
              sets.DistinctBy(x => x.SetId).Count() == 260, "SQL multi-page projections, same day and legacy walking");

        var fake = new Feed(records.Where(a => range.Contains(a.Date)).ToArray(), range, check);
        var cosmos = new CosmosAnalyticsSource(fake);
        var metrics = new ReadMetrics();
        var projected = await metrics.Collect(cosmos.Activities(range, default), 1000, default);
        var details = await metrics.Collect(cosmos.Strength(range, default), 1000, default);
        check(metrics.Pages == 7 && metrics.RequestCharge == 3.5 && fake.Calls == 2, "simulated page charges and empty pages");
        check(activities.OrderBy(a => a.Id).SequenceEqual(projected.OrderBy(a => a.Id)), "provider scalar parity");
        var p = AnalysisPeriod.Create(null, null, today, new())!;
        string Report(List<ActivityRow> rows, List<StrengthRow> strength) => JsonSerializer.Serialize(
            AnalysisEngine.Calculate(new(p, new(), rows, default), strength));
        check(Report(activities, sets) == Report(projected, details), "provider report parity including strength");

        try
        {
            await metrics.Collect(cosmos.Activities(range, default), 200, default);
            throw new Exception("expected row limit");
        }
        catch (AnalysisTooLargeException) { check(fake.LastPage == 2, "stop before loading remaining pages"); }
        using var cts = new CancellationTokenSource();
        fake.Cancel = cts;
        try
        {
            await metrics.Collect(cosmos.Activities(range, cts.Token), 1000, cts.Token);
            throw new Exception("expected cancellation");
        }
        catch (OperationCanceledException) { check(fake.LastPage == 2, "cancellation between pages"); }
        try
        {
            await metrics.Collect(new SqlAnalyticsSource(db).Activities(range, cts.Token), 1000, cts.Token);
            throw new Exception("SQL cancellation expected");
        }
        catch (OperationCanceledException) { check(true, "SQL cancellation before connection"); }
    }

    private static bool Thin(string query) =>
        new[] { "rawPayload", "notes", "laps", "payloadReference", "SELECT *" }
            .All(s => !query.Contains(s, StringComparison.OrdinalIgnoreCase));

    // Synthetic SDK pages built separately from the SQL projections, in arbitrary order.
    private sealed class Feed(Activity[] records, DateRange expected, Action<bool, string> check) : IAnalyticsFeed
    {
        public int Calls;
        public int LastPage;
        public CancellationTokenSource? Cancel;

        public async IAsyncEnumerable<AnalysisPage<T>> Pages<T>(QueryDefinition query, QueryRequestOptions options,
            [EnumeratorCancellation] CancellationToken ct)
        {
            Calls++;
            var sql = query.QueryText;
            var parameters = query.GetQueryParameters().ToDictionary(x => x.Name, x => x.Value);
            check(options.PartitionKey.Equals(new PartitionKey(CosmosRecordStore.OwnerId)) &&
                  options.MaxItemCount == AnalyticsOptions.PageSize && Thin(sql) && sql.Contains("c.documentType") &&
                  sql.Contains("c.date >= @from") && sql.Contains("c.date <= @to") &&
                  Equals(parameters["@from"], expected.From.ToString("yyyy-MM-dd")) &&
                  Equals(parameters["@to"], expected.To.ToString("yyyy-MM-dd")), "partition and bounds");
            check(typeof(T) == typeof(ActivityRow)
                ? !sql.Contains("exercises") && sql.Contains("averageHeartRate AS heartRate")
                : sql.Contains("JOIN s IN e.sets") && sql.Contains("s.weightKg"), "Cosmos projection");
            IEnumerable<object> input = typeof(T) == typeof(ActivityRow)
                ? records.Select(a => new { a.Id, a.Date, a.Type, a.DurationSeconds, a.Energy, a.Rpe,
                    DistanceKm = a.Walking?.DistanceKm ?? a.Running?.DistanceKm, TrainingLoad = a.Walking?.TrainingLoad,
                    HeartRate = a.Running?.AverageHeartRate, Pace = a.Running?.AveragePaceSecondsPerKm })
                : records.SelectMany(a => a.Exercises.SelectMany(e => e.Sets.Select(s => new
                    { ActivityId = a.Id, a.Date, a.CreatedAt, ExerciseId = e.Id, Name = e.ExerciseName,
                      SetId = s.Id, s.SetNumber, s.Reps, s.WeightKg })));
            LastPage = 1;
            yield return new([], .5);
            foreach (var page in input.Reverse().Chunk(AnalyticsOptions.PageSize))
            {
                await Task.Yield();
                ct.ThrowIfCancellationRequested();
                LastPage++;
                var json = JsonSerializer.Serialize(page, CosmosRecordStore.JsonOptions);
                yield return new(JsonSerializer.Deserialize<T[]>(json, CosmosRecordStore.JsonOptions)!, .5);
                Cancel?.Cancel();
            }
        }
    }
}
