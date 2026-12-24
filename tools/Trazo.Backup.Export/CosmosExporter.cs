using System.Text.Json;

namespace Trazo.Backup.Export;

internal sealed class CosmosExporter(ReadSession session)
{
    internal async Task<BackupReport> ExportAsync(string path, ReadOnlyMemory<byte> password,
        CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (password.Length is < 16 or > 1024) throw new ArgumentException("Invalid passphrase length.");
        var destination = Path.GetFullPath(path);
        if (!destination.EndsWith(".trazo-backup", StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(Path.GetDirectoryName(destination)) || Path.Exists(destination))
            throw new IOException("Invalid or existing destination.");

        try
        {
            var start = DateTime.UtcNow;
            var inventory = await SourceInventory.LoadAsync(session, cancellation);
            var manifest = new BackupManifest(1, start, inventory.Activities.Count, inventory.Measurements.Count);
            var records = new LogicalRecords(session, inventory);
            return await PortableBackup.CreateAsync(destination, password, manifest, records.Activities(),
                records.Measurements(), cancellation, ct => inventory.ValidateAsync(session, ct));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException
            or InvalidOperationException or OverflowException or System.Text.DecoderFallbackException)
        {
            throw new InvalidDataException("Malformed source document.");
        }
    }
}
