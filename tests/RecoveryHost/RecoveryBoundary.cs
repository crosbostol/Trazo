using System.Net;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Progress.Api.Persistence;

namespace Trazo.Rehearsal;

internal sealed class RecoveryBoundary(bool privateCopy) : IStartupFilter
{
    internal static void PrepareProcess(string hash)
    {
        // No fallback to a developer's connection, credentials, hosting startup or port.
        string[] prefixes = ["ASPNETCORE_", "Kestrel__", "ConnectionStrings__", "Database__", "Cosmos__",
            "Auth__", "Azure_", "SQLCONNSTR_", "SQLAZURECONNSTR_", "CUSTOMCONNSTR_", "Logging__"];
        foreach (string key in Environment.GetEnvironmentVariables().Keys)
        {
            var name = key.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ? key[7..] : key;
            if (prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
                name.ToUpperInvariant() is "URLS" or "HTTP_PORTS" or "HTTPS_PORTS" or "HOSTINGSTARTUPASSEMBLIES")
                Environment.SetEnvironmentVariable(key, null);
        }
        Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Rehearsal");
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Rehearsal");
        Environment.SetEnvironmentVariable("Database__ReadOnly", "true");
        Environment.SetEnvironmentVariable("Auth__PasswordHash", hash);
    }

    internal static void Configure(IWebHostBuilder host) => Configure(host, false);

    internal static void Configure(IWebHostBuilder host, bool privateCopy)
    {
        var run = Guid.NewGuid().ToString("N");
        host.UseEnvironment("Rehearsal");
        host.ConfigureServices((context, services) =>
        {
            var settings = context.Configuration;
            if (settings.GetSection("Kestrel:Endpoints").GetChildren().Any() ||
                settings["Database:Provider"] != "SqlServer" || !settings.GetValue<bool>("Database:ReadOnly") ||
                settings.GetValue<bool>("Database:Initialize") || settings.GetValue<bool>("Database:SeedDemo") ||
                services.Any(d => d.ServiceType == typeof(CosmosRecordStore)))
                throw new InvalidOperationException("Unexpected storage or listener.");
            services.AddLogging(logging => logging.ClearProviders());
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.Cookie.Name = $"trazo-recovery-{run}";
                options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
                options.Events.OnSigningIn = ctx =>
                {
                    ctx.Properties.IsPersistent = false;
                    return Task.CompletedTask;
                };
            });
            services.PostConfigure<AntiforgeryOptions>(options => options.Cookie.Name = $"trazo-recovery-csrf-{run}");
            services.AddSingleton<IStartupFilter>(new RecoveryBoundary(privateCopy));
        });
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        var html = RecoveryShell.Load(privateCopy);
        app.Use(async (context, proceed) =>
        {
            var req = context.Request;
            var response = context.Response;
            var expected = $"127.0.0.1:{context.Connection.LocalPort}";
            if (!IPAddress.Loopback.Equals(context.Connection.LocalIpAddress) ||
                !IPAddress.Loopback.Equals(context.Connection.RemoteIpAddress) ||
                req.Host.Value != expected ||
                (req.Headers.TryGetValue("Origin", out var origin) && origin != "http://" + expected) ||
                (req.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site.ToString() is not ("same-origin" or "none")))
            {
                response.StatusCode = 403;
                return;
            }
            response.OnStarting(() =>
            {
                response.Headers.CacheControl = "no-store";
                response.Headers.ContentSecurityPolicy = "default-src 'self'; connect-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
                response.Headers["Referrer-Policy"] = "no-referrer";
                response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
                return Task.CompletedTask;
            });
            if (req.Method is not ("GET" or "HEAD") &&
                !(req.Method == "POST" && req.Path.Value is "/api/auth/login" or "/api/auth/logout"))
            {
                response.StatusCode = 405;
                return;
            }

            if (req.Path == "/api/database-info" || req.Path == "/api/database-info/")
            {
                // The normal endpoint calls relational GetDbConnection().
                if (!(await context.AuthenticateAsync()).Succeeded) { response.StatusCode = 401; return; }
                await response.WriteAsJsonAsync(new { database = "Memoria local", isDemo = true, hasLegacySeedHistory = false });
                return;
            }
            if (RecoveryShell.IsPage(req.Path.Value ?? ""))
            {
                response.ContentType = "text/html; charset=utf-8";
                if (req.Method == "GET") await response.WriteAsync(html);
            }
            else if (req.Path.StartsWithSegments("/api") ||
                req.Path.StartsWithSegments("/assets") && Path.HasExtension(req.Path.Value))
                await proceed();
            else
                response.StatusCode = 404;
        });
        next(app);
    };
}
