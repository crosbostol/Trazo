using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Progress.Api.Data;
using Progress.Api.Persistence;
using Progress.Api.Security;
using Trazo.CosmosLocal;

if (args is ["--check"]) { Emulator.Check(); return 0; }
var scale = args is ["--synthetic", "--scale"];
var fitScale = args is ["--synthetic", "--fit-scale"];
if ((!scale && !fitScale && args is not ["--synthetic"]) || !Console.IsInputRedirected || !Console.IsOutputRedirected) return 2;
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
var ct = timeout.Token;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; timeout.Cancel(); };
var hash = await Console.In.ReadLineAsync(ct);
if (hash == null || !PersonalAuthenticator.IsValidHash(hash)) return 2;
var emulator = new Emulator(await Console.In.ReadLineAsync(ct) ?? "");
Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_PROGRESS_API", Path.GetFullPath("backend"));
Environment.SetEnvironmentVariable("Database__Provider", "Cosmos");
Environment.SetEnvironmentVariable("Database__Initialize", "false");
Environment.SetEnvironmentVariable("Database__SeedDemo", "false");
Environment.SetEnvironmentVariable("Cosmos__Endpoint", "invalid");
Environment.SetEnvironmentVariable("Auth__PasswordHash", hash);
try
{
    await emulator.RunAsync(async db =>
    {
        await Host("records", "restart");
        await Host("records", "recover");
        await RecoveryChecks.RunAsync(emulator, db, ct);
        await Host("restored", "finish");
        if (fitScale) await FitScale.Run(db, ct);
        if (scale) await RecoveryChecks.ScaleAsync(emulator, ct);
    }, ct);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error is CosmosException cosmos
        ? $"Local Cosmos HTTP {(int)cosmos.StatusCode} substatus {cosmos.SubStatusCode}"
        : $"Local test failed: {error.GetType().Name}");
    if (error is IOException && error.Message.StartsWith("Cosmos read failed (HTTP "))
        Console.Error.WriteLine(error.Message);
    Console.Error.WriteLine(error.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("CosmosLocal")));
    return 1;
}

async Task Host(string container, string expected)
{
    await using var app = new WebApplicationFactory<ProgressDbContext>().WithWebHostBuilder(host =>
    {
        host.UseEnvironment("Development");
        host.ConfigureServices((context, services) =>
        {
            if (context.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any() ||
                context.Configuration["Database:Provider"] != "Cosmos") throw new InvalidOperationException();
            services.RemoveAll<CosmosRecordStore>();
            services.AddSingleton(_ => emulator.Store(container));
            services.AddLogging(logging => logging.ClearProviders());
        });
    });
    app.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
    using var client = app.CreateClient();
    if (client.BaseAddress?.Host != "127.0.0.1") throw new InvalidOperationException();
    Console.WriteLine($"READY {client.BaseAddress} {emulator.DatabaseName}");
    if (await Console.In.ReadLineAsync(ct) != expected) throw new OperationCanceledException();
}
