using System.Text.RegularExpressions;
using Progress.Api.DTOs;
using Progress.Api.Models;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Progress.Api.Services;

if (args is ["--fit-stdin"] && Console.IsInputRedirected)
{
    // Local decoder contract check. Never print or persist source values.
    while (Console.ReadLine() is string line)
    {
        try
        {
            var input = JsonSerializer.Deserialize<FitImport>(line, FitSeries.Json)!;
            var data = input.Prepare();
            var a = new Activity { Date = input.Date, Type = ActivityType.Running };
            input.Merge(a);
            FitSeries.Read(data);
            Console.WriteLine($"PASS FIT contract and compression ({data.Length} bytes of Base64)");
        }
        catch (Exception e)
        {
            Console.WriteLine($"FAIL FIT {e.GetType().Name} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("FitSeries.cs") || l.Contains("FitImport.cs"))}");
            Environment.ExitCode = 1;
        }
    }
    return;
}

// A partial FIT may improve one lap metric without replacing the user's notes or other measurements.
var target = new Activity { Date = new(2025, 3, 1), Type = ActivityType.Running, DurationSeconds = 61,
    Notes = "manual", Rpe = 4, SubjectiveNotes = "bien", Energy = 3 };
target.Running = new RunningDetails { ActivityId = target.Id, AverageHeartRate = 125, MaxHeartRate = 162,
    Laps = [new() { ActivityId = target.Id, LapNumber = 1, DurationSeconds = 61, DistanceKm = 0.2 }] };
var fit = new FitImport(new string('a', 64), "running", target.Date, target.Id, "Centro", "ignored",
    new() { TotalDurationSeconds = 60, AverageHeartRate = 128,
        Laps = [new() { LapNumber = 1, DurationSeconds = 60 }] },
    new(1, 60000, 60, [0], [0], [0], [0], [128], [null], [null], [null], [], [], [], null, null));
fit.Prepare();
fit.Merge(target);
if (target is not { DurationSeconds: 60, Notes: "manual", Rpe: 4, SubjectiveNotes: "bien", Energy: 3,
    Running: { AverageHeartRate: 128, MaxHeartRate: 162, Laps: [{ DurationSeconds: 60, DistanceKm: 0.2 }] } })
    throw new Exception("FIT merge lost a legacy value.");
Console.WriteLine("PASS FIT priority, partial lap and subjective data preservation");

// Disposable loopback host for the shared activity reader, without credentials or data stores.
var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
await using var app = builder.Build();
app.MapPost("/", async (HttpRequest request, CancellationToken ct) =>
{
    var input = await ActivityInput.ReadAsync(request, ct);
    if (input.Error != null) return input.Error;
    using var payload = input.Request!.RawPayload;
    return Results.Ok(new { raw = payload?.RootElement.GetRawText(), type = input.Request.Type.ToString() });
});
app.Urls.Add("http://127.0.0.1:0");
await app.StartAsync();
using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(app.Urls.Single()) };
void Check(bool valid, string what)
{
    if (!valid) throw new Exception(what);
}
async Task<JsonElement> Send(string body, int expected = 400)
{
    using var response = await client.PostAsync("/", new StringContent(body, Encoding.UTF8, "application/json"));
    var text = await response.Content.ReadAsStringAsync();
    Check((int)response.StatusCode == expected, text);
    var result = JsonSerializer.Deserialize<JsonElement>(text);
    if (expected == 400)
    {
        Check(!text.Contains("PRIVATE") && !text.Contains("Exception"), "sensitive data");
        foreach (var issue in result.GetProperty("issues").EnumerateArray())
            Check(result.GetProperty("errors").TryGetProperty(issue.GetProperty("path").GetString()!, out _), "legacy errors");
    }
    return result;
}
static JsonElement Issue(JsonElement result, string path) =>
    result.GetProperty("issues").EnumerateArray().First(i => i.GetProperty("path").GetString() == path);

var syntax = Issue(await Send("{\r\n\"notes\":\"ñ😀\",}"), "$");
Check(syntax.GetProperty("line").GetInt32() == 2 && syntax.GetProperty("byteColumn").GetInt32() > 15, "byte position");
foreach (var body in new[] { "null", "1", "[]", "{" }) Issue(await Send(body), "$");

var mixed = await Send("""
{"type":"PRIVATE","date":"2026-02-31","durationSeconds":"PRIVATE","rawPayload":{"PRIVATE":"PRIVATE"},
 "running":{"laps":[{},{"durationSeconds":417.6}]},"exercises":[{"sets":[{"side":2,"weightKg":"PRIVATE"}]}]}
""");
foreach (var key in new[] { "type", "date", "durationSeconds", "exercises[0].sets[0].side", "exercises[0].sets[0].weightKg" }) Issue(mixed, key);
Check(Issue(mixed,"running.laps[1].durationSeconds").GetProperty("received").GetDecimal() == 417.6m, "decimal duration");
var missing = await Send("{}");
foreach (var key in new[] { "date", "type", "durationSeconds" }) Issue(missing, key);
var domain = await Send("""
{"date":"2026-01-01","type":"Running","durationSeconds":10,"running":{
"averageHeartRate":180,"maxHeartRate":150,"runningDurationSeconds":9,"walkingDurationSeconds":2,
"laps":[{"lapNumber":1,"durationSeconds":9},{"lapNumber":1,"durationSeconds":8},null]}}
""");
Issue(domain, "running.averageHeartRate");
Issue(domain, "running.laps[1].lapNumber");
Issue(domain, "running.laps[2]");
Issue(domain, "running.laps");
Check(Issue(domain, "running.runningDurationSeconds").GetProperty("relatedPaths").GetArrayLength() == 2, "related fields");
var sets = await Send("""
{"date":"2026-01-01","type":"Strength","durationSeconds":60,"exercises":[
{"exerciseName":"X","order":1,"sets":[{"setNumber":1,"reps":0,"durationSeconds":5},{"setNumber":1,"reps":-1,"weightKg":-1},null]}]}
""");
foreach (var key in new[] {"setNumber","reps","weightKg"}) Issue(sets,"exercises[0].sets[1]."+key);
Issue(sets, "exercises[0].sets[2]");
var raw = """{"id":9007199254740993,"n":1e400, "n":1.234567890123456789}""";
var ok = await Send("""{"DATE":"2026-01-01","type":"running","durationSeconds":10,"running":{"averageCadence":0,"minElevationMeters":-20,"laps":[{"lapNumber":1,"durationSeconds":11}]},"rawPayload":""" + raw + "}", 200);
Check(ok.GetProperty("raw").GetString() == raw, "payload changed");
await Send("""{"date":"2026-01-01","type":"Strength","durationSeconds":10,"exercises":[{"exerciseName":"X","order":0,"sets":[{"setNumber":1,"reps":0,"durationSeconds":1,"weightKg":0}]}]}""", 200);
var walking = await Send("""{"date":"2026-01-01","type":"Walking","durationSeconds":10,"walking":{"steps":-1,"averagePaceSecondsPerKm":0,"aerobicTrainingEffect":6}}""");
foreach (var key in new[] {"steps","averagePaceSecondsPerKm","aerobicTrainingEffect"}) Issue(walking,"walking."+key);
// Compare the public guide with the creation contract, not the read model.
var guide = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "ai-import.txt"));
var rules = guide.Split("## Seis ejemplos")[0];
foreach (var model in new[] { typeof(CreateActivityRequest), typeof(RunningDetails), typeof(WalkingDetails),
    typeof(RunningLap), typeof(ExerciseRequest), typeof(SetRequest) })
    foreach (var property in model.GetProperties().Where(p => p.Name != "ActivityId"))
    {
        var key = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
        Check(Regex.IsMatch(rules, $@"\b{key}\b"), $"Missing guide field {model.Name}.{key}");
    }
foreach (var name in Enum.GetNames<SetSide>().Concat(Enum.GetNames<ActivityType>()))
    Check(Regex.IsMatch(rules, $@"\b{name}\b"), $"Missing enum {name}");
var types = new HashSet<string>();
foreach (Match block in Regex.Matches(guide, @"```json\s*([\s\S]+?)\s*```"))
{
    var body = block.Groups[1].Value;
    var result = await Send(body, 200);
    Check(types.Add(result.GetProperty("type").GetString()!), "Repeated example");
    using var original = JsonDocument.Parse(body);
    if (original.RootElement.TryGetProperty("rawPayload", out var rawValue))
        Check(result.GetProperty("raw").GetString() == rawValue.GetRawText(), "Example payload changed");
}
Check(types.SetEquals(Enum.GetNames<ActivityType>()), "Expected one example per activity type");
Console.WriteLine($"PASS guide fields, enums and {types.Count} HTTP round trips");
await app.StopAsync();
Console.WriteLine("PASS HTTP import binding, syntax, domain, nested issues, redaction, legacy errors and exact payload");
