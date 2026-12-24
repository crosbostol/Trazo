using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Progress.Api.Data;
using Progress.Api.Models;
using Trazo.Integration;

await using var factory = LocalApplication.Create(options => options.UseInMemoryDatabase("integration"));
using var client = factory.CreateClient();
using (var scope = factory.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ProgressDbContext>();
    if (!db.Database.IsInMemory()) throw new InvalidOperationException("Expected ephemeral storage.");
    if (args.Length != 0)
    {
        if (args is not ["--history", var size] || !int.TryParse(size, out var count) ||
            count is not (100 or 1000 or 10000)) throw new ArgumentException("Invalid fixture size.");
        // The first 84 days always contain the same 60 runs. All additional rows are older.
        var end = new DateOnly(2026, 1, 4);
        db.Activities.AddRange(Enumerable.Range(0, count).Select(i => new Activity
        {
            Id = new Guid(i + 1, 0, 0, new byte[8]),
            Type = ActivityType.Running, Date = end.AddDays(-(i * 7 / 5)),
            DurationSeconds = 1800, Rpe = 4, Notes = "fixture-private-text",
            Running = new() { DistanceKm = 5, TotalDurationSeconds = 1800,
                AveragePaceSecondsPerKm = 360, AverageHeartRate = 140 + i % 3 }
        }));
        await db.SaveChangesAsync();
    }
}
Console.WriteLine($"READY {client.BaseAddress}");
await Console.In.ReadLineAsync();
