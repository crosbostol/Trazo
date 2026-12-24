using Microsoft.EntityFrameworkCore;
using Progress.Api.Data;
using Trazo.Backup;

namespace Trazo.Rehearsal;

internal static class StoreChecks
{
    internal static async Task RunAsync()
    {
        static async Task Reject<T>(Func<Task> action) where T : Exception
        {
            try { await action(); }
            catch (T) { return; }
            throw new Exception("A failure was expected.");
        }
        using var input = new SyntheticArchive();
        await input.BuildAsync(default);
        var isolated = new RehearsalStore();
        var builder = new DbContextOptionsBuilder<ProgressDbContext>();
        await Reject<InvalidOperationException>(() => Task.Run(() => isolated.ConfigureReadOnly(builder)));
        input.Content.GetBuffer()[input.Content.Length - 1] ^= 1;
        await Reject<InvalidDataException>(() => isolated.LoadAsync(input, default));
        await Reject<InvalidOperationException>(() => Task.Run(() => isolated.ConfigureReadOnly(builder)));
        input.Content.GetBuffer()[input.Content.Length - 1] ^= 1;
        input.Content.Position = 0;
        await Reject<OperationCanceledException>(() => isolated.LoadAsync(input, new CancellationToken(true)));
        await isolated.LoadAsync(input, default);
        await Reject<InvalidOperationException>(() => isolated.LoadAsync(input, default));
        isolated.ConfigureReadOnly(builder);
        await using var db = new ProgressDbContext(builder.Options);
        var run = await db.Activities.Include(x => x.Running!).ThenInclude(x => x.Laps).SingleAsync(x => x.Running != null);
        using var payload = run.RawPayload;
        if (!db.Database.IsInMemory() || await db.Activities.CountAsync() != 3 ||
            await db.BodyMeasurements.CountAsync() != 1 || run.RawPayloadJson != SyntheticArchive.Json ||
            run.Running!.Laps.Count != 1 || await db.DataProtectionKeys.AnyAsync())
            throw new Exception("Data mismatch.");
        db.Activities.Remove(run);
        await Reject<InvalidOperationException>(() => Task.FromResult(db.SaveChanges()));
        await Reject<InvalidOperationException>(() => db.SaveChangesAsync());
        Console.WriteLine("PASS authenticated staging, cancellation, exact readback, single use and sync/async write barriers");
    }
}
