using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Progress.Api.Data;
using Progress.Api.Models;
using Progress.Api.Persistence;
using Progress.Api.Services;

namespace Progress.Api.Endpoints;

public static class FitEndpoints
{
    public sealed record Lookup(DateOnly Date, string Hash);
    public sealed record Candidate(Guid Id, DateOnly Date, int DurationSeconds, double? DistanceKm,
        int? AverageHeartRate, string? FitHash);

    private static async Task<IResult> ReadSeries(Guid id, HttpContext http, CosmosRecordStore store, CancellationToken ct)
    {
        // The authenticated activity response already contains the key. Do not read
        // the activity (or its original payload) again or put the fingerprint in URLs.
        var hash = http.Request.Headers["X-Fit-Hash"].ToString();
        if (!FitSeries.ValidHash(hash)) return Results.BadRequest();
        var bytes = await store.ReadBytesAsync(FitDocument.Key(hash), CosmosRecordStore.OwnerId, ct);
        if (bytes == null) return Results.NotFound();
        try
        {
            var detail = JsonSerializer.Deserialize<FitDocument>(bytes, CosmosActivityCodec.JsonOptions);
            if (detail == null || detail.ActivityId != id) return Results.NotFound();
            var data = detail.Verify(id, hash);
            if (data.Length > FitSeries.MaxEncoded) return Results.Problem(statusCode: 422);
            http.Response.Headers.Vary = "Accept-Encoding, X-Fit-Hash";
            // Reuse the validated, checksummed gzip produced at import.
            if (http.Request.GetTypedHeaders().AcceptEncoding?.Any(e =>
                e.Value.Equals("gzip", StringComparison.OrdinalIgnoreCase) && e.Quality != 0) == true)
            {
                var compressed = Convert.FromBase64String(data);
                http.Response.Headers.ContentEncoding = "gzip";
                return Results.Bytes(compressed, "application/json");
            }
            return Results.Json(FitSeries.Read(data), FitSeries.Json);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException or FormatException)
        {
            return Results.Problem(statusCode: 422);
        }
    }

    public static void MapFitApi(this WebApplication app, bool cosmos)
    {
        var group = app.MapGroup("/api/activities/fit").RequireAuthorization();
        if (cosmos) group.MapGet("/{id:guid}", ReadSeries);
        group.MapPost("/matches", async Task<IResult> (Lookup query, HttpContext http, CancellationToken ct) =>
        {
            if (!FitSeries.ValidHash(query.Hash) || query.Date == default) return Results.BadRequest();
            if (cosmos)
            {
                var store = http.RequestServices.GetRequiredService<CosmosRecordStore>();
                return Results.Ok(await store.QueryAsync<Candidate>("""
                    SELECT c.id, c.date, c.durationSeconds, c.running.distanceKm AS distanceKm,
                           c.running.averageHeartRate AS averageHeartRate, c.fitHash
                    FROM c WHERE c.documentType = "activity" AND c.type = "Running"
                    AND (c.date = @date OR c.fitHash = @hash)
                    """, new Dictionary<string, object?> { ["date"] = query.Date.ToString("yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture), ["hash"] = query.Hash }, ct));
            }
            var db = http.RequestServices.GetRequiredService<ProgressDbContext>();
            return Results.Ok(await db.Activities.Where(a => a.Type == ActivityType.Running &&
                (a.Date == query.Date || a.FitHash == query.Hash)).Select(a => new Candidate(a.Id, a.Date,
                    a.DurationSeconds, a.Running!.DistanceKm, a.Running.AverageHeartRate, a.FitHash)).ToListAsync(ct));
        });

        group.MapPost("/", async Task<IResult> (HttpRequest http, CancellationToken ct) =>
        {
            if (!http.HasJsonContentType()) return Results.StatusCode(415);
            if (http.ContentLength > FitSeries.MaxBytes) return Results.StatusCode(413);
            var limits = http.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (limits is { IsReadOnly: false }) limits.MaxRequestBodySize = FitSeries.MaxBytes;
            FitImport input;
            string data;
            try
            {
                input = await JsonSerializer.DeserializeAsync<FitImport>(http.Body, FitSeries.Json, ct)
                    ?? throw new InvalidDataException();
                data = input.Prepare();
            }
            catch (Exception e) when (e is InvalidDataException or JsonException)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["FIT"] = ["Archivo inválido o incompleto."] });
            }

            var services = http.HttpContext.RequestServices;
            var store = cosmos ? services.GetRequiredService<CosmosRecordStore>() : null;
            var db = cosmos ? null : services.GetRequiredService<ProgressDbContext>();
            JsonObject? root = null;
            Activity? activity;
            if (input.TargetId is not Guid target)
                activity = new Activity { Type = ActivityType.Running, Date = input.Date };
            else if (store != null)
            {
                var found = await store.ReadFitTargetAsync(target, ct);
                activity = found?.Activity;
                root = found?.Root;
            }
            else activity = await db!.Activities.Include(a => a.Running!).ThenInclude(r => r.Laps)
                .SingleOrDefaultAsync(a => a.Id == target, ct);
            if (activity == null) return Results.NotFound();
            using var raw = activity.RawPayload;
            if (activity.Type != ActivityType.Running || activity.FitHash != null) return Results.Conflict();
            try { input.Merge(activity); }
            catch (InvalidDataException)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> {
                    ["FIT"] = ["Las métricas combinadas son incompatibles. Revisa la carrera elegida."] });
            }
            if (store != null)
            {
                if (!await store.SaveFitAsync(activity, root, input.Series, data, ct)) return Results.Conflict();
            }
            else
            {
                if (input.TargetId is null) db!.Activities.Add(activity);
                db!.Add(new SqlFitDetail { Hash = input.Hash, ActivityId = activity.Id, Data = data });
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
                catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException
                    { Number: 2601 or 2627 }) { return Results.Conflict(); }
            }
            return Results.Ok(new { activity.Id });
        });
    }
}
