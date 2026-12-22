using System.Text.RegularExpressions;
using Progress.Api.DTOs;
using Progress.Api.Models;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Progress.Api.Services;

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
