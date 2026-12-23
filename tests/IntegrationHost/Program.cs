using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Progress.Api.Data;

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
    if (!scope.ServiceProvider.GetRequiredService<ProgressDbContext>().Database.IsInMemory())
        throw new InvalidOperationException("Expected ephemeral storage.");
}
Console.WriteLine($"READY {client.BaseAddress}");
await Console.In.ReadLineAsync();
