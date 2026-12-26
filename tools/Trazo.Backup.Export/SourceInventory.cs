using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Progress.Api.Persistence;

namespace Trazo.Backup.Export;

internal sealed record Stamp(string Id, string Type, string ETag)
{
    internal static Stamp From(JsonElement row)
    {
        string id = row.GetProperty("id").GetString() ?? "";
        string type = row.GetProperty("documentType").GetString() ?? "";
        string tag = row.GetProperty("_etag").GetString() ?? "";
        if (row.GetProperty("ownerId").GetString() != CosmosActivityCodec.OwnerId ||
            string.IsNullOrWhiteSpace(tag) || tag.Length > 256 || id.Length > 128)
            throw new InvalidDataException("Invalid source identity.");
        switch (type)
        {
            case "activity" when Canonical(id):
            case "body" when id.StartsWith("body-", StringComparison.Ordinal) && Canonical(id[5..]):
            case "fitDetail" when Regex.IsMatch(id, @"\Afit-[a-f0-9]{64}\z"):
            case "payloadChunk" when Regex.IsMatch(id, @"\Apayload-(?:[a-f0-9]{32}-)?[a-f0-9]{64}-[0-9]{6}\z"):
                return new(id, type, tag);
            default:
                throw new InvalidDataException("Unexpected document in the personal partition.");
        }
    }

    private static bool Canonical(string id) =>
        Guid.TryParseExact(id, "D", out var value) && value != Guid.Empty && value.ToString("D") == id;
}

internal sealed class SourceInventory
{
    private readonly Dictionary<string, Stamp> entries = new(StringComparer.Ordinal);
    internal readonly HashSet<string> Fits = [];
    internal readonly List<Stamp> Activities = [];
    internal readonly List<Stamp> Measurements = [];
    internal static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    internal static async Task<SourceInventory> LoadAsync(ReadSession session, CancellationToken ct)
    {
        var inventory = new SourceInventory();
        var logicalIds = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var stamp in Scan(session, ct))
        {
            if (!inventory.entries.TryAdd(stamp.Id, stamp))
                throw new InvalidDataException("Duplicate physical document.");
            if (stamp.Type == "payloadChunk") continue;
            if (stamp.Type == "fitDetail") { inventory.Fits.Add(stamp.Id); continue; }
            bool body = stamp.Type == "body";
            if (!logicalIds.Add(body ? stamp.Id[5..] : stamp.Id) || logicalIds.Count > 100_000)
                throw new InvalidDataException("Duplicate ID or too many records for v1.");
            (body ? inventory.Measurements : inventory.Activities).Add(stamp);
        }
        return inventory;
    }

    internal Stamp TakeFit(string id) => Fits.Remove(id)
        ? entries[id] : throw new InvalidDataException("Missing or shared FIT document.");

    internal Stamp Chunk(string id) =>
        entries.TryGetValue(id, out var entry) && entry.Type == "payloadChunk"
            ? entry : throw new InvalidDataException("Missing referenced fragment.");

    internal async Task ValidateAsync(ReadSession session, CancellationToken ct)
    {
        // The initial inventory is no longer needed after verification. Consume
        // it to detect additions, deletions, duplicates or ETag changes in any order.
        await foreach (var current in Scan(session, ct))
            if (!entries.Remove(current.Id, out var original) || current != original)
                throw new InvalidDataException("Source changed during export.");
        if (entries.Count != 0) throw new InvalidDataException("Document disappeared during export.");
    }

    private static async IAsyncEnumerable<Stamp> Scan(ReadSession session,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var tokens = new HashSet<string>();
        int count = 0;
        string? token = null;
        do
        {
            var page = await session.InventoryAsync(token, ct);
            using var document = JsonDocument.Parse(page.Content, Strict);
            var rows = document.RootElement.GetProperty("Documents");
            if (document.RootElement.TryGetProperty("_count", out var size) && size.GetInt32() != rows.GetArrayLength())
                throw new InvalidDataException("Incomplete inventory page.");
            foreach (var row in rows.EnumerateArray())
            {
                ct.ThrowIfCancellationRequested();
                if (++count > 250_000) throw new InvalidDataException("Physical inventory limit exceeded.");
                yield return Stamp.From(row);
            }
            token = page.Continuation;
            if (string.IsNullOrEmpty(token)) yield break;
            if (tokens.Count >= 10_000 || !tokens.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))))
                throw new InvalidDataException("Inventory pagination failed to converge.");
        } while (true);
    }
}
