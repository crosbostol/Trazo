using System.Runtime.CompilerServices;
using System.Text.Json;
using Progress.Api.Models;
using Progress.Api.Persistence;

namespace Trazo.Backup.Export;

internal sealed class LogicalRecords(ReadSession session, SourceInventory inventory)
{
    internal async IAsyncEnumerable<Activity> Activities([EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var expected in inventory.Activities)
        {
            var bytes = await session.ItemAsync(expected.Id, ct);
            using var doc = Open(bytes, expected);
            var root = doc.RootElement;
            ValidateFields(root, typeof(Activity));
            var raw = root.GetProperty("rawPayloadJson");
            if (raw.ValueKind is not (JsonValueKind.Null or JsonValueKind.String))
                throw new InvalidDataException("Invalid original JSON field.");
            List<CosmosPayloadChunk>? chunks = null;
            if (root.TryGetProperty("payloadReference", out var reference) && reference.ValueKind != JsonValueKind.Null)
            {
                if (raw.ValueKind != JsonValueKind.Null)
                    throw new InvalidDataException("Ambiguous payload.");
                var manifest = reference.Deserialize<CosmosPayloadReference>(CosmosActivityCodec.JsonOptions)
                    ?? throw new InvalidDataException("Missing payload reference.");
                chunks = await ReadChunksAsync(manifest, expected, ct);
            }
            ct.ThrowIfCancellationRequested();
            var activity = CosmosActivityCodec.Decode(bytes, chunks);
            using var payload = activity.RawPayload;
            if (activity.Id.ToString("D") != expected.Id ||
                (chunks is null && activity.RawPayloadJson != raw.GetString()))
                throw new InvalidDataException("Activity could not be reconstructed exactly.");
            if (activity.FitHash is string hash)
            {
                var stamp = inventory.TakeFit(FitDocument.Key(hash));
                using var detail = Open(await session.ItemAsync(stamp.Id, ct), stamp);
                var fit = detail.RootElement.Deserialize<FitDocument>(CosmosActivityCodec.JsonOptions)
                    ?? throw new InvalidDataException("Missing FIT document.");
                activity.FitArchive = fit.Verify(activity.Id, hash);
                if (root.TryGetProperty("fitMetrics", out var derived))
                    VerifyMetrics(derived, activity.FitArchive);
            }
            yield return activity;
        }
        if (inventory.Fits.Count != 0) throw new InvalidDataException("Orphan FIT document.");
    }

    // Backups retain the series and regenerate the derived summary on restore.
    // Never silently discard fields we cannot reproduce exactly.
    private static void VerifyMetrics(JsonElement stored, string archive)
    {
        var expected = Progress.Api.Analytics.FitMetrics.Calculate(FitSeries.Read(archive));
        if (!JsonElement.DeepEquals(stored, JsonSerializer.SerializeToElement(expected, CosmosActivityCodec.JsonOptions)))
            throw new InvalidDataException("FIT metrics differ from the verified series.");
    }

    private async Task<List<CosmosPayloadChunk>> ReadChunksAsync(CosmosPayloadReference manifest, Stamp parent,
        CancellationToken ct)
    {
        const int maxBytes = 16 * 1024 * 1024;
        if (manifest.ByteLength is < 1 or > maxBytes || manifest.CompressedLength is < 1 or > maxBytes + 65536 ||
            manifest.ChunkCount != (manifest.CompressedLength + CosmosActivityCodec.ChunkBytes - 1) / CosmosActivityCodec.ChunkBytes ||
            !Digest(manifest.StorageSha256) || !Digest(manifest.Sha256) ||
            manifest.Generation is not null && manifest.Generation != Guid.Parse(parent.Id).ToString("N"))
            throw new InvalidDataException("Invalid payload bounds or identity.");

        var chunks = new List<CosmosPayloadChunk>(manifest.ChunkCount);
        for (int i = 0; i < manifest.ChunkCount; i++)
        {
            string id = CosmosActivityCodec.ChunkId(manifest.StorageSha256, i, manifest.Generation);
            var expected = inventory.Chunk(id);
            var bytes = await session.ItemAsync(id, ct);
            using var doc = Open(bytes, expected);
            var row = doc.RootElement;
            int expectedLength = Math.Min(CosmosActivityCodec.ChunkBytes,
                manifest.CompressedLength - i * CosmosActivityCodec.ChunkBytes);
            var chunk = row.Deserialize<CosmosPayloadChunk>(CosmosActivityCodec.JsonOptions);
            if (chunk is null || row.GetProperty("number").GetInt32() != i ||
                chunk.Data?.Length != 4 * ((expectedLength + 2) / 3))
                throw new InvalidDataException("Invalid fragment.");
            chunks.Add(chunk);
        }
        // The shared codec verifies both SHA-256 digests, decoded length and UTF-8.
        return chunks;

        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    }

    internal async IAsyncEnumerable<BodyMeasurement> Measurements([EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var expected in inventory.Measurements)
        {
            var bytes = await session.ItemAsync(expected.Id, ct);
            using var doc = Open(bytes, expected);
            var root = doc.RootElement;
            ValidateFields(root, typeof(BodyMeasurement));
            var id = root.GetProperty("measurementId").GetGuid();
            if ("body-" + id.ToString("D") != expected.Id)
                throw new InvalidDataException("Measurement ID mismatch.");
            yield return new BodyMeasurement
            {
                Id = id,
                Date = root.GetProperty("date").Deserialize<DateOnly>(),
                WeightKg = root.GetProperty("weightKg").GetDouble(),
                BodyFatPercentage = root.TryGetProperty("bodyFatPercentage", out var fat) ? fat.Deserialize<double?>() : null,
                Notes = root.TryGetProperty("notes", out var notes) ? notes.GetString() : null
            };
        }
    }

    private static JsonDocument Open(byte[] bytes, Stamp expected)
    {
        var doc = JsonDocument.Parse(bytes, SourceInventory.Strict);
        try
        {
            if (Stamp.From(doc.RootElement) != expected ||
                expected.Type != "payloadChunk" && doc.RootElement.GetProperty("schemaVersion").GetInt32() != 1)
                throw new InvalidDataException("Source changed or unsupported schema.");
            return doc;
        }
        catch
        {
            doc.Dispose();
            throw;
        }
    }

    // A permissive deserialize alone would manufacture IDs and timestamps from
    // model initializers, and could silently drop fields from a future schema.
    private static readonly JsonSerializerOptions Contract = new(JsonSerializerOptions.Web);

    private static void ValidateFields(JsonElement row, Type model)
    {
        var properties = Contract.GetTypeInfo(model).Properties;
        bool root = model == typeof(Activity) || model == typeof(BodyMeasurement);
        foreach (var field in row.EnumerateObject())
        {
            if (root && field.Name is "ownerId" or "documentType" or "schemaVersion" or "_etag" or "_rid" or "_self" or "_attachments" or "_ts")
                continue;
            if (model == typeof(BodyMeasurement) && field.Name == "measurementId" ||
                model == typeof(Activity) && field.Name == "payloadReference") continue;
            if (model == typeof(Activity) && field.Name == "fitMetrics" &&
                row.TryGetProperty("fitHash", out var hash) && hash.ValueKind == JsonValueKind.String) continue;
            if (field.Name == "rawPayload" || !properties.Any(p => p.Name == field.Name))
                throw new InvalidDataException("Unexpected source field.");
        }
        foreach (var property in properties)
        {
            var type = property.PropertyType;
            bool list = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
            if (!row.TryGetProperty(property.Name, out var field) || field.ValueKind == JsonValueKind.Null)
            {
                if (list || type.IsValueType && Nullable.GetUnderlyingType(type) is null || property.Name == "exerciseName")
                    throw new InvalidDataException("Missing required source field.");
                continue;
            }
            if (list)
                foreach (var element in field.EnumerateArray()) ValidateFields(element, type.GenericTypeArguments[0]);
            else if (type == typeof(RunningDetails) || type == typeof(WalkingDetails))
                ValidateFields(field, type);
        }
    }
}
