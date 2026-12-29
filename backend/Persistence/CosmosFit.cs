using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using Progress.Api.Models;
using Progress.Api.Analytics;

namespace Progress.Api.Persistence;

public sealed partial class CosmosRecordStore
{
    // Keep the original raw payload (or its chunk manifest) untouched.
    internal async Task<(Activity Activity, JsonObject Root)?> ReadFitTargetAsync(Guid id, CancellationToken ct)
    {
        var bytes = await ReadBytesAsync(id.ToString("D"), OwnerId, ct);
        if (bytes is null) return null;
        var root = JsonNode.Parse(bytes)!.AsObject();
        if (root["documentType"]?.GetValue<string>() != "activity") return null;
        return (root.Deserialize<Activity>(JsonOptions)!, root);
    }

    internal Task<bool> SaveFitAsync(Activity activity, JsonObject? original, FitSeries series, string data, CancellationToken ct)
    {
        string? etag = null;
        if (original is null)
            original = JsonNode.Parse(CosmosActivityCodec.Encode(activity).DocumentBytes)!.AsObject();
        else
        {
            etag = original["_etag"]?.GetValue<string>() ?? throw new InvalidDataException("ETag missing.");
            foreach (var key in new[] { "_etag", "_ts", "_self", "_attachments", "_rid" }) original.Remove(key);
            original["running"] = JsonSerializer.SerializeToNode(activity.Running, JsonOptions);
            original["durationSeconds"] = activity.DurationSeconds;
            original["fitHash"] = activity.FitHash;
            original["commune"] = activity.Commune;
            original["updatedAt"] = activity.UpdatedAt.ToString("O");
        }
        var bytes = WithMetrics(original, series);
        return CommitFitAsync(activity.Id, bytes, FitDocument.Create(activity.Id, activity.FitHash!, data), etag, ct);
    }

    internal static byte[] WithMetrics(JsonObject root, FitSeries series)
    {
        root["fitMetrics"] = JsonSerializer.SerializeToNode(FitMetrics.Calculate(series), JsonOptions);
        return JsonSerializer.SerializeToUtf8Bytes(root, JsonOptions);
    }

    private async Task<bool> CommitFitAsync(Guid id, byte[] bytes, FitDocument fit, string? etag, CancellationToken ct)
    {
        var detail = JsonSerializer.SerializeToUtf8Bytes(fit, JsonOptions);
        if (bytes.Length > CosmosActivityCodec.MaximumDocumentBytes || detail.Length > CosmosActivityCodec.MaximumDocumentBytes ||
            bytes.Length + detail.Length > 1_900_000)
            throw new BadHttpRequestException("La carrera y el detalle exceden el límite de escritura.", 413);

        using var summary = new MemoryStream(bytes);
        using var stream = new MemoryStream(detail);
        var options = new TransactionalBatchItemRequestOptions { EnableContentResponseOnWrite = false, IfMatchEtag = etag };
        var batch = container.CreateTransactionalBatch(new PartitionKey(OwnerId));
        if (etag is null) batch.CreateItemStream(summary, options);
        else batch.ReplaceItemStream(id.ToString("D"), summary, options);
        batch.CreateItemStream(stream, new TransactionalBatchItemRequestOptions { EnableContentResponseOnWrite = false });
        try
        {
            using var result = await batch.ExecuteAsync(ct);
            if (result.IsSuccessStatusCode) return true;
            if (result.Any(item => item.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed
                or HttpStatusCode.NotFound)) return false;
            throw new CosmosPersistenceException();
        }
        catch (CosmosException) { throw new CosmosPersistenceException(); }
    }
}
