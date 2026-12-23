using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Progress.Api.Data;
using Progress.Api.Models;

// Run the application's actual entry point and middleware in a child process.
// No additional provider, flag or authentication bypass in the deployed API.
var backend = Path.GetFullPath("backend");
var dist = Path.GetFullPath("frontend/dist");
if (!File.Exists(Path.Combine(dist, "index.html")))
    throw new InvalidOperationException("Build the frontend and run from the repository root.");

Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_PROGRESS_API", backend);
Environment.SetEnvironmentVariable("ASPNETCORE_WEBROOT", dist);
Environment.SetEnvironmentVariable("Database__Provider", "SqlServer");
Environment.SetEnvironmentVariable("Database__Initialize", "false");
Environment.SetEnvironmentVariable("Database__SeedDemo", "false");
Environment.SetEnvironmentVariable("ConnectionStrings__Progress", "");
await using var factory = new WebApplicationFactory<ProgressDbContext>().WithWebHostBuilder(host =>
{
    host.UseEnvironment("Development");
    host.ConfigureServices(services =>
    {
        services.RemoveAll<IDbContextOptionsConfiguration<ProgressDbContext>>();
        services.AddDbContext<ProgressDbContext>(options => options.UseInMemoryDatabase("integration"));
    });
});
factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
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
