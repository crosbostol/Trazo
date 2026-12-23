using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Progress.Api.Analytics;
using Progress.Api.Endpoints;
using Progress.Api.Models;

internal static class HttpChecks
{
    public static async Task Run(Action<bool, string> check, DateOnly today)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Analytics:Pairs"] = "7" });
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = 401;
                return Task.CompletedTask;
            };
        });
        builder.Services.AddAuthorization();
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
        var source = new MemorySource();
        builder.Services.AddSingleton<TimeProvider>(new StatisticsChecks.Clock(new(2026, 1, 5, 2, 0, 0, TimeSpan.Zero)));
        builder.Services.AddAnalytics(false);
        builder.Services.AddSingleton<IAnalyticsSource>(source);
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapAnalytics();
        app.MapPost("/test-session", (HttpContext context) => context.SignInAsync(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "synthetic")], "test"))));
        await app.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            { BaseAddress = new Uri(app.Urls.Single()) };
        const string url = "/api/analytics";
        check((await client.GetAsync(url)).StatusCode == HttpStatusCode.Unauthorized && source.Reads == 0, "protected read");
        (await client.PostAsync("/test-session", null)).EnsureSuccessStatusCode();
        foreach (var invalid in new[] { "from=2026-01-01", "to=2026-01-01", "from=2025-02-29&to=2025-03-01",
            "from=2025-01-01&to=2026-01-01", "from=2026-01-04&to=2026-01-01",
            "from=2026-01-05&to=2026-01-09", "includeStrength=invalid" })
            check((await client.GetAsync(url + "?" + invalid)).StatusCode == HttpStatusCode.BadRequest &&
                  source.Reads == 0, "invalid range before reads");

        async Task<JsonElement> Get(string query = "")
        {
            var body = await client.GetStringAsync(url + query);
            check(!body.Contains("rawPayload") && !body.Contains("notes") && !body.Contains("requestCharge"),
                "scalar response");
            return JsonSerializer.Deserialize<JsonElement>(body);
        }
        var empty = await Get("?includeStrength=true");
        check(empty.GetProperty("totals").GetProperty("sessions").GetInt32() == 0 &&
              empty.GetProperty("period").GetProperty("asOf").GetDateTime().Date == today.ToDateTime(default) &&
              source.Reads == 1 && source.SetReads == 0 && source.Range!.Days == 91, "empty, Santiago and cost");
        source.Rows.Add(new() { Id = Guid.NewGuid(), Date = today, DurationSeconds = 600, DistanceKm = 1, Pace = 600 });
        var sparse = await Get("?from=2026-01-04&to=2026-01-08");
        var pace = sparse.GetProperty("insights").EnumerateArray().Single(x => x.GetProperty("code").GetString() == "run.pace");
        check(sparse.GetProperty("totals").GetProperty("sessions").GetInt32() == 1 &&
              sparse.GetProperty("period").GetProperty("selected").GetProperty("days").GetInt32() == 1 &&
              pace.GetProperty("status").GetString() == "Insufficient" &&
              pace.GetProperty("samples")[0].GetProperty("missing").GetInt32() == 7 &&
              !pace.TryGetProperty("result", out _), "insert, future cutoff, custom threshold and status");
        for (int i = 0; i < 20; i++)
        {
            var id = Guid.NewGuid();
            source.Rows.Add(new() { Id = id, Type = ActivityType.Strength, Date = today, DurationSeconds = 350 });
            source.Sets.Add(new() { ActivityId = id, Date = today, ExerciseId = Guid.NewGuid(), Name = "A" + i, Reps = 4 });
        }
        var summary = await Get();
        check(source.Reads == 3 && source.SetReads == 0 &&
              !summary.GetProperty("strength").GetProperty("detailsRequested").GetBoolean(), "no sets by default");
        var detail = await Get("?includeStrength=true");
        check(source.Reads == 4 && source.SetReads == 1 && source.SetRange!.Days == 84 &&
              detail.GetProperty("strength").GetProperty("exerciseCount").GetInt32() == 20,
              "one set batch across sessions, exercises and pages");
        source.Rows.Clear();
        var deleted = await Get();
        check(deleted.GetProperty("totals").GetProperty("sessions").GetInt32() == 0, "deletion without invalidation");
        source.Rows.AddRange(Enumerable.Repeat(new ActivityRow { Date = today }, AnalyticsOptions.MaxSessions + 1));
        var limit = await client.GetAsync(url);
        check((int)limit.StatusCode == 422 && (await limit.Content.ReadAsStringAsync()).Contains("analytics_limit"),
            "no conclusions on truncated data");
        await app.StopAsync();
    }

    private sealed class MemorySource : IAnalyticsSource
    {
        public readonly List<ActivityRow> Rows = [];
        public readonly List<StrengthRow> Sets = [];
        public int Reads, SetReads;
        public DateRange? Range, SetRange;
        public IAsyncEnumerable<AnalysisPage<ActivityRow>> Activities(DateRange range, CancellationToken ct)
        {
            Reads++;
            Range = range;
            return Pages(Rows.Where(r => range.Contains(r.Date)), ct);
        }
        public IAsyncEnumerable<AnalysisPage<StrengthRow>> Strength(DateRange range, CancellationToken ct)
        {
            SetReads++;
            SetRange = range;
            return Pages(Sets.Where(r => range.Contains(r.Date)), ct);
        }
        private static async IAsyncEnumerable<AnalysisPage<T>> Pages<T>(IEnumerable<T> rows,
            [EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var page in rows.Chunk(13))
            {
                ct.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return new(page);
            }
        }
    }
}
