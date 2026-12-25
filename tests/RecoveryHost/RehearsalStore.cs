using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Progress.Api.Data;
using Progress.Api.Models;
using Trazo.Backup;

namespace Trazo.Rehearsal;

internal sealed class RehearsalStore
{
    private readonly InMemoryDatabaseRoot root = new();
    private readonly string name = Guid.NewGuid().ToString("N");
    private bool ready;

    internal void ConfigureReadOnly(DbContextOptionsBuilder options)
    {
        if (!ready) throw new InvalidOperationException("The archive has not been checked.");
        options.UseInMemoryDatabase(name, root).AddInterceptors(new BlockWrites());
    }

    private sealed class BlockWrites : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result)
            => throw new InvalidOperationException("Read-only recovery.");
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Read-only recovery.");
    }

    internal Task<BackupReport> LoadAsync(SyntheticArchive archive, CancellationToken ct) =>
        LoadAsync(archive.Content, archive.Secret, ct);

    internal async Task<BackupReport> LoadAsync(Stream source, byte[] secret, CancellationToken ct)
    {
        BackupReport report;
        if (ready) throw new InvalidOperationException("A new rehearsal requires a new store.");
        var options = new DbContextOptionsBuilder<ProgressDbContext>().UseInMemoryDatabase(name, root).Options;
        var expected = new Dictionary<Guid, byte[]>();
        await using (var db = new ProgressDbContext(options))
        {
            if (!db.Database.IsInMemory() || await db.Activities.AnyAsync(ct) || await db.BodyMeasurements.AnyAsync(ct))
                throw new InvalidOperationException("Expected empty memory.");
            var payloads = new List<JsonDocument>();
            try
            {
                // Keep staged objects private until both authenticated passes agree.
                report = PortableBackup.ReplayVerified(source, secret, item =>
                {
                    expected.Add(item.Id, Digest(item));
                    if (item.RawPayloadJson is string raw)
                    {
                        // The replay reader owns its JsonDocument only until this callback returns.
                        item.RawPayload = JsonDocument.Parse(raw);
                        payloads.Add(item.RawPayload);
                    }
                    db.Activities.Add(item);
                }, item =>
                {
                    expected.Add(item.Id, Digest(item));
                    db.BodyMeasurements.Add(item);
                }, ct);
                await db.SaveChangesAsync(ct);
            }
            finally { foreach (var payload in payloads) payload.Dispose(); }
        }

        // A different context must reconstruct the complete graph from the provider.
        await using var reader = new ProgressDbContext(options);
        await foreach (var item in reader.Activities.AsNoTracking()
            .Include(x => x.Running!).ThenInclude(r => r.Laps.OrderBy(l => l.LapNumber))
            .Include(x => x.Walking)
            .Include(x => x.Exercises.OrderBy(e => e.Order)).ThenInclude(e => e.Sets.OrderBy(s => s.SetNumber))
            .AsAsyncEnumerable().WithCancellation(ct))
        {
            using var payload = item.RawPayload;
            Match(item.Id, Digest(item));
        }
        await foreach (var item in reader.BodyMeasurements.AsNoTracking().AsAsyncEnumerable().WithCancellation(ct))
            Match(item.Id, Digest(item));
        if (expected.Count != 0) throw new InvalidDataException("Incomplete readback.");
        ct.ThrowIfCancellationRequested();
        ready = true;
        return report;

        void Match(Guid id, byte[] actual)
        {
            if (!expected.Remove(id, out var digest) || !actual.AsSpan().SequenceEqual(digest))
                throw new InvalidDataException("Readback mismatch.");
        }
    }

    private static byte[] Digest<T>(T item)
    {
        var bytes = Records.Encode(item);
        try { return SHA256.HashData(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
