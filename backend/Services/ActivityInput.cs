using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Progress.Api.DTOs;
using Progress.Api.Models;

namespace Progress.Api.Services;

public sealed record ImportIssue(string Path, string Code, string Message, string? Expected = null,
    decimal? Received = null, long? Line = null, long? ByteColumn = null, string[]? RelatedPaths = null)
{
    public const int Limit = 50;
}

public static class ActivityInput
{
    public static async Task<(CreateActivityRequest? Request, IResult? Error)> ReadAsync(HttpRequest http, CancellationToken ct)
    {
        if (!http.HasJsonContentType()) return (null, Results.StatusCode(415));
        var options = http.HttpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        JsonDocument? document;
        try { document = await http.ReadFromJsonAsync<JsonDocument>(options, ct); }
        catch (JsonException ex)
        {
            // Positions are one-based. A byte offset is not a textarea character offset.
            return Invalid([new("$", "invalid_json", "JSON inválido. Revisa comillas, comas y llaves.",
                Line: ex.LineNumber + 1, ByteColumn: ex.BytePositionInLine + 1)]);
        }

        using (document)
        {
            if (document == null || document.RootElement.ValueKind != JsonValueKind.Object)
                return Invalid([new("$", "object_required", "Se esperaba una actividad como objeto JSON.", "object")]);

            var root = document.RootElement;
            CreateActivityRequest request;
            try { request = root.Deserialize<CreateActivityRequest>(options)!; }
            catch (JsonException)
            {
                // Diagnose only known contract members. Never echo exception text, user keys or payload.
                var errors = new List<ImportIssue>();
                Inspect(root, typeof(CreateActivityRequest), "", options, errors);
                if (errors.Count == 0) errors.Add(new("$", "invalid_format", "Revisa el formato de la actividad."));
                return Invalid(errors);
            }

            var issues = RequestValidation.Validate(request);
            if (issues.Count != 0) return Invalid(issues);
            return (request, null);
        }
    }

    static (CreateActivityRequest?, IResult) Invalid(List<ImportIssue> issues)
    {
        var errors = issues.GroupBy(x => x.Path).ToDictionary(g => g.Key, g => g.Select(x => x.Message).ToArray());
        return (null, Results.ValidationProblem(errors, title: "Revisa los datos de la actividad.",
            extensions: new Dictionary<string, object?> { ["issues"] = issues, ["issueLimitReached"] = issues.Count >= ImportIssue.Limit }));
    }

    // Only run this additional walk on a failed binding. Use the same JSON options as the actual POST.
    static void Inspect(JsonElement value, Type type, string path, JsonSerializerOptions options, List<ImportIssue> errors)
    {
        if (type == typeof(JsonDocument) || errors.Count >= ImportIssue.Limit) return;
        if (value.ValueKind == JsonValueKind.Null && (Nullable.GetUnderlyingType(type) != null ||
            type == typeof(string) || path is "walking" or "running" or "exercises")) return;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            if (value.ValueKind != JsonValueKind.Array)
                errors.Add(new(path, "array_required", "Se esperaba una lista.", "array"));
            else
            {
                int index = 0;
                foreach (var child in value.EnumerateArray())
                {
                    if (errors.Count >= ImportIssue.Limit) break;
                    Inspect(child, type.GenericTypeArguments[0], $"{path}[{index++}]", options, errors);
                }
            }
            return;
        }

        if (type.IsClass && type != typeof(string))
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new(path, "object_required", "Se esperaba un objeto.", "object"));
                return;
            }
            var properties = options.GetTypeInfo(type).Properties;
            var seen = new HashSet<string>();
            foreach (var member in value.EnumerateObject())
            {
                if (errors.Count >= ImportIssue.Limit) return;
                var known = properties.FirstOrDefault(p => p.Name.Equals(member.Name, StringComparison.OrdinalIgnoreCase));
                if (known == null) continue;
                seen.Add(known.Name);
                Inspect(member.Value, known.PropertyType, path.Length == 0 ? known.Name : $"{path}.{known.Name}", options, errors);
            }
            if (type == typeof(CreateActivityRequest))
                foreach (var name in new[] { "type", "date", "durationSeconds" })
                    if (!seen.Contains(name) && errors.Count < ImportIssue.Limit)
                        errors.Add(new(name, "required", "Falta este campo obligatorio."));
            return;
        }

        try { value.Deserialize(type, options); }
        catch (JsonException)
        {
            var scalar = Nullable.GetUnderlyingType(type) ?? type;
            var nullable = scalar != type;
            decimal? received = path.EndsWith(".durationSeconds", StringComparison.Ordinal)
                && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var seconds) ? seconds : null;
            errors.Add(scalar == typeof(DateOnly) ? new(path, "invalid_date", "Usa una fecha válida AAAA-MM-DD.", "YYYY-MM-DD")
                : scalar == typeof(ActivityType) ? new(path, "invalid_enum", "Usa Running, Strength, Walking, Cycling, Hiking u Other.", "ActivityType")
                : scalar == typeof(SetSide) ? new(path, "invalid_enum", "Usa Left, Right, Both o null.", "SetSide")
                : scalar == typeof(int) ? new(path, "integer_required", "Se esperaba un entero de 32 bits" + (nullable ? " o null." : "."), "integer", received)
                : scalar == typeof(double) ? new(path, "number_required", "Se esperaba un número o null.", "number")
                : scalar == typeof(Guid) ? new(path, "invalid_id", "Omite el identificador al crear la actividad.")
                : new(path, "string_required", "Se esperaba texto.", "string"));
        }
    }
}
