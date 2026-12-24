using System.Security.Cryptography;
using Progress.Api.Models;

namespace Trazo.Backup;

public static class PortableBackup
{
    // The caller owns and clears the UTF-8 passphrase and disposes source payloads.
    // Only publish a fully re-read, verified file in the destination directory.
    public static async Task<BackupReport> CreateAsync(string path, ReadOnlyMemory<byte> passphrase,
        BackupManifest manifest, IAsyncEnumerable<Activity> activities, IAsyncEnumerable<BodyMeasurement> measurements,
        CancellationToken cancellation = default, Func<CancellationToken, Task>? validateSource = null)
    {
        cancellation.ThrowIfCancellationRequested();
        manifest.Validate();
        string destination = Path.GetFullPath(path);
        if (!destination.EndsWith(".trazo-backup", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected a .trazo-backup file.");
        if (File.Exists(destination)) throw new IOException("Backup already exists.");
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, $"{Guid.NewGuid():N}.trazo-backup.partial");
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            BackupReport result;
            using (file)
            {
                result = await WriteAsync(file, passphrase, manifest, activities, measurements, cancellation);
                file.Flush(flushToDisk: true);
                file.Position = 0;
                if (Verify(file, passphrase.Span, cancellation) != result)
                    throw new InvalidDataException("Backup verification failed.");
                // A paginated source may have changed while writing or verifying.
                cancellation.ThrowIfCancellationRequested();
                if (validateSource is not null) await validateSource(cancellation);
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(temp, destination, overwrite: false);
            return result;
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    internal static async Task<BackupReport> WriteAsync(Stream file, ReadOnlyMemory<byte> passphrase,
        BackupManifest manifest, IAsyncEnumerable<Activity> activities, IAsyncEnumerable<BodyMeasurement> measurements,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        manifest.Validate();
        using var frames = new EncryptedFrames(file, passphrase.Span, writing: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var inventory = new Inventory(manifest);
        frames.WriteHeader();

        void Append<T>(T record)
        {
            cancellation.ThrowIfCancellationRequested();
            var json = Records.Encode(record);
            try
            {
                hash.AppendData(json);
                hash.AppendData("\n"u8);
                frames.Write(json);
            }
            finally { CryptographicOperations.ZeroMemory(json); }
        }

        Append(manifest);
        await foreach (var activity in activities.WithCancellation(cancellation))
        {
            inventory.Add(activity);
            Append(activity);
        }
        await foreach (var measurement in measurements.WithCancellation(cancellation))
        {
            inventory.Add(measurement);
            Append(measurement);
        }
        cancellation.ThrowIfCancellationRequested();
        inventory.Complete();
        var digest = Convert.ToHexStringLower(hash.GetHashAndReset());
        frames.Write(Records.Encode(new Trailer(digest)), final: true);
        return new(manifest, digest);
    }

    // Verification consumes the entire stream. No data escapes before the final tag and EOF.
    public static BackupReport Verify(Stream file, ReadOnlySpan<byte> passphrase, CancellationToken cancellation = default)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var frames = new EncryptedFrames(file, passphrase, writing: false);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            T Read<T>(int limit = EncryptedFrames.MaxRecordBytes) where T : class
            {
                cancellation.ThrowIfCancellationRequested();
                var json = frames.Read(limit);
                try
                {
                    hash.AppendData(json);
                    hash.AppendData("\n"u8);
                    return Records.Decode<T>(json);
                }
                finally { CryptographicOperations.ZeroMemory(json); }
            }

            var manifest = Read<BackupManifest>(EncryptedFrames.MaxControlBytes);
            manifest.Validate();
            var inventory = new Inventory(manifest);
            for (int i = 0; i < manifest.Activities; i++)
            {
                var activity = Read<Activity>();
                using var payload = activity.RawPayload;
                inventory.Add(activity);
            }
            for (int i = 0; i < manifest.Measurements; i++)
                inventory.Add(Read<BodyMeasurement>());
            inventory.Complete();
            cancellation.ThrowIfCancellationRequested();
            var trailer = Records.Decode<Trailer>(frames.Read(EncryptedFrames.MaxControlBytes, final: true));
            var digest = Convert.ToHexStringLower(hash.GetHashAndReset());
            if (digest != trailer.Sha256 || file.ReadByte() != -1)
                throw new InvalidDataException("Invalid backup digest or trailing bytes.");
            return new(manifest, digest);
        }
        catch (Exception error) when (error is CryptographicException or EndOfStreamException)
        {
            throw new InvalidDataException("Invalid backup or passphrase.");
        }
    }
}
