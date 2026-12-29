using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Progress.Api.Data;

namespace Trazo.Integration;

// Only used by local test executables. Never register a test provider in the API.
internal static class LocalApplication
{
    internal static WebApplicationFactory<ProgressDbContext> Create(
        Action<DbContextOptionsBuilder> configureStore, Action<IWebHostBuilder>? configureHost = null)
    {
        var dist = Path.GetFullPath("frontend/dist");
        if (!File.Exists(Path.Combine(dist, "index.html")))
            throw new InvalidOperationException("Build the frontend and run from the repository root.");
        Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_PROGRESS_API", Path.GetFullPath("backend"));
        Environment.SetEnvironmentVariable("ASPNETCORE_WEBROOT", dist);
        Environment.SetEnvironmentVariable("Database__Provider", "SqlServer");
        Environment.SetEnvironmentVariable("Database__Initialize", "false");
        Environment.SetEnvironmentVariable("Database__SeedDemo", "false");
        Environment.SetEnvironmentVariable("ConnectionStrings__Progress", "");

        var factory = new WebApplicationFactory<ProgressDbContext>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Development");
            host.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ProgressDbContext>>();
                services.AddDbContext<ProgressDbContext>(configureStore);
            });
            configureHost?.Invoke(host);
        });
        factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        return factory;
    }
}
