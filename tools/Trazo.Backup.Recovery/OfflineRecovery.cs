using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Progress.Api.Models;
using Progress.Api.Persistence;

namespace Trazo.Backup.Recovery;

internal sealed record Comparison(int SourceOnly, int Identical, int Different, int ReferenceOnly)
{
    internal bool HasExistingRecords => Identical + Different + ReferenceOnly != 0;
}

internal sealed record Simulation(BackupManifest Manifest, int Fragments, int Documents, long DocumentBytes);

internal static class OfflineRecovery
{
    internal static Comparison Compare(Stream source, ReadOnlySpan<byte> passphrase,
        Stream reference, ReadOnlySpan<byte> referencePassphrase, CancellationToken ct = default)
    {
        // Logical hashes exclude archive timestamps, order and random encryption.
        var existing = new Dictionary<Guid, byte[]>();
        PortableBackup.ReplayVerified(reference, referencePassphrase,
            activity => existing.Add(activity.Id, Digest(activity)),
            body => existing.Add(body.Id, Digest(body)), ct);

        int sourceOnly = 0, identical = 0, different = 0;
        void CompareOne<T>(Guid id, T record)
        {
            if (!existing.Remove(id, out var previous)) sourceOnly++;
            else if (previous.AsSpan().SequenceEqual(Digest(record))) identical++;
            else different++;
        }
        PortableBackup.ReplayVerified(source, passphrase,
            activity => CompareOne(activity.Id, activity), body => CompareOne(body.Id, body), ct);
        return new(sourceOnly, identical, different, existing.Count);
    }

    private static byte[] Digest<T>(T record)
    {
        var json = Records.Encode(record);
        try { return SHA256.HashData(json); }
        finally { CryptographicOperations.ZeroMemory(json); }
    }

    internal static Simulation Simulate(Stream file, ReadOnlySpan<byte> passphrase,
        MemorySandbox target, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        target.RequireState(0);
        int activities = 0, measurements = 0, fragments = 0, documents = 0;
        long bytes = 0;

        void Create(string id, byte[] content)
        {
            ct.ThrowIfCancellationRequested();
            if (content.Length > CosmosActivityCodec.MaximumDocumentBytes)
                throw new InvalidDataException("Document exceeds the storage limit.");
            target.Create(id, content);
            documents++;
            bytes += content.Length;
        }

        void RoundTripActivity(Activity original)
        {
            target.BeginRecord(documents);
            var expectedHash = Digest(original);
            var encoded = CosmosActivityCodec.Encode(original);
            foreach (var chunk in encoded.Chunks)
                Create(chunk.Id, JsonSerializer.SerializeToUtf8Bytes(chunk, CosmosActivityCodec.JsonOptions));
            string id = original.Id.ToString("D");
            Create(id, encoded.DocumentBytes);
            var root = target.Read(id);
            ValidateEnvelope(root, id, "activity");
            var chunks = new List<CosmosPayloadChunk>();
            foreach (var chunk in encoded.Chunks)
            {
                ct.ThrowIfCancellationRequested();
                chunks.Add(JsonSerializer.Deserialize<CosmosPayloadChunk>(target.Read(chunk.Id), CosmosActivityCodec.JsonOptions)
                    ?? throw new InvalidDataException("Missing fragment."));
            }
            var actual = CosmosActivityCodec.Decode(root, chunks);
            using var payload = actual.RawPayload;
            if (original.FitHash is string hash)
            {
                var fit = FitDocument.Create(original.Id, hash, original.FitArchive!);
                Create(fit.Id, JsonSerializer.SerializeToUtf8Bytes(fit, CosmosActivityCodec.JsonOptions));
                actual.FitArchive = JsonSerializer.Deserialize<FitDocument>(target.Read(fit.Id), CosmosActivityCodec.JsonOptions)!
                    .Verify(original.Id, hash);
                fragments++;
            }
            // The Cosmos codec treats historical unspecified timestamps as UTC.
            // Compare their exact ticks in the original representation.
            actual.CreatedAt = DateTime.SpecifyKind(actual.CreatedAt, original.CreatedAt.Kind);
            actual.UpdatedAt = DateTime.SpecifyKind(actual.UpdatedAt, original.UpdatedAt.Kind);
            if (actual.RawPayloadJson != original.RawPayloadJson || !expectedHash.AsSpan().SequenceEqual(Digest(actual)))
                throw new InvalidDataException("Activity readback mismatch.");
            activities++;
            fragments += chunks.Count;
        }

        void RoundTripMeasurement(BodyMeasurement original)
        {
            target.BeginRecord(documents);
            string id = "body-" + original.Id.ToString("D");
            var row = JsonSerializer.SerializeToNode(original, CosmosActivityCodec.JsonOptions)!.AsObject();
            row["id"] = id;
            row["measurementId"] = original.Id;
            row["ownerId"] = CosmosActivityCodec.OwnerId;
            row["documentType"] = "body";
            row["schemaVersion"] = 1;
            Create(id, JsonSerializer.SerializeToUtf8Bytes(row));
            var bytes = target.Read(id);
            ValidateEnvelope(bytes, id, "body");
            var readback = JsonNode.Parse(bytes)!.AsObject();
            readback["id"] = readback["measurementId"]!.DeepClone();
            foreach (string name in new[] { "measurementId", "ownerId", "documentType", "schemaVersion" })
                readback.Remove(name);
            var actual = Records.Decode<BodyMeasurement>(JsonSerializer.SerializeToUtf8Bytes(readback));
            if (!Digest(original).AsSpan().SequenceEqual(Digest(actual)))
                throw new InvalidDataException("Measurement readback mismatch.");
            measurements++;
        }

        try
        {
            var result = PortableBackup.ReplayVerified(file, passphrase, RoundTripActivity, RoundTripMeasurement, ct);
            target.RequireState(documents);
            if (result.Manifest.Activities != activities || result.Manifest.Measurements != measurements ||
                documents != activities + measurements + fragments)
                throw new InvalidDataException("Readback counts differ.");
            return new(result.Manifest, fragments, documents, bytes);
        }
        finally { target.ReleaseBuffers(); }
    }

    private static void ValidateEnvelope(byte[] bytes, string id, string type)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var row = document.RootElement;
        if (row.GetProperty("id").GetString() != id || row.GetProperty("documentType").GetString() != type ||
            row.GetProperty("ownerId").GetString() != CosmosActivityCodec.OwnerId ||
            row.GetProperty("schemaVersion").GetInt32() != 1)
            throw new InvalidDataException("Invalid storage envelope.");
    }
}
