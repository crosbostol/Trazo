using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Progress.Api.Models;
using Progress.Api.Persistence;
using static FakeReads;

// The transport only receives projected rows for inventories. All full records
// have to be requested via the partition-checked point-read double.
internal sealed class SyntheticStore
{
    internal readonly FakeReads Reads = new();
    internal readonly Dictionary<string, JsonObject> Items = [];
    internal readonly List<JsonObject> Index = [];
    internal Action? BeforeFinalScan;
    internal bool RepeatToken;
    internal int Scans;
    internal int PageSize = 3;

    internal SyntheticStore()
    {
        Reads.Query = token =>
        {
            if (token is null && ++Scans == 2) BeforeFinalScan?.Invoke();
            int start = token == null ? -1 : int.Parse(token);
            var page = start == -1 ? [] : Index.Skip(start).Take(PageSize).ToArray();
            int next = Math.Max(start, 0) + page.Length;
            return Reply(JsonSerializer.SerializeToUtf8Bytes(new { Documents = page, _count = page.Length }),
                RepeatToken ? "0" : next < Index.Count ? next.ToString() : null, charge: 2);
        };
        Reads.Read = id => Items.TryGetValue(id, out var value)
            ? Reply(JsonSerializer.SerializeToUtf8Bytes(value))
            : Reply(status: HttpStatusCode.NotFound);
    }

    internal JsonObject Add(JsonObject value)
    {
        var id = value["id"]!.GetValue<string>();
        value["_etag"] = $"\"synthetic-{Items.Count}\"";
        Items.Add(id, value);
        var row = new JsonObject();
        foreach (string field in new[] { "id", "ownerId", "documentType", "_etag" })
            row[field] = value[field]!.DeepClone();
        Index.Add(row);
        return value;
    }

    internal JsonObject Add(Activity activity, bool legacy = false)
    {
        var encoded = CosmosActivityCodec.Encode(activity);
        var root = JsonNode.Parse(encoded.DocumentBytes)!.AsObject();
        if (legacy) root["payloadReference"]!.AsObject().Remove("generation");
        foreach (var chunk in encoded.Chunks)
        {
            var item = legacy ? chunk with { Id = CosmosActivityCodec.ChunkId(chunk.Sha256, chunk.Number) } : chunk;
            Add(JsonSerializer.SerializeToNode(item, CosmosActivityCodec.JsonOptions)!.AsObject());
        }
        return Add(root);
    }

    internal JsonObject Add(BodyMeasurement measurement)
    {
        var item = JsonSerializer.SerializeToNode(measurement, CosmosActivityCodec.JsonOptions)!.AsObject();
        item["id"] = "body-" + measurement.Id;
        item["measurementId"] = measurement.Id;
        item["documentType"] = "body";
        item["ownerId"] = "personal";
        item["schemaVersion"] = 1;
        return Add(item);
    }
}
