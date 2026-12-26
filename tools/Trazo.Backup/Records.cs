using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Progress.Api.Models;

namespace Trazo.Backup;

public sealed record BackupManifest(int SchemaVersion, DateTime CreatedUtc, int Activities, int Measurements)
{
    internal void Validate()
    {
        if (SchemaVersion != 1 || CreatedUtc == default || CreatedUtc.Kind != DateTimeKind.Utc ||
            Activities < 0 || Measurements < 0 || (long)Activities + Measurements > 100_000)
            throw new InvalidDataException("Invalid manifest or unsupported schema.");
    }
}

public sealed record BackupReport(BackupManifest Manifest, string Sha256);
internal sealed record Trailer(string Sha256);

internal static class Records
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type == typeof(Activity))
            {
                // Optional v1 extension. Legacy records omit all three FIT fields.
                var archive = info.CreateJsonPropertyInfo(typeof(string), "fitArchive");
                archive.Get = target => ((Activity)target).FitArchive;
                archive.Set = (target, value) => ((Activity)target).FitArchive = (string?)value;
                archive.ShouldSerialize = (_, value) => value is not null;
                info.Properties.Add(archive);
                // Preserve exact JSON text, including unknown fields and number lexemes.
                info.Properties.Remove(info.Properties.Single(p => p.Name == "rawPayload"));
                info.Properties.Single(p => p.Name == "rawPayloadJson").Set = (target, value) =>
                    ((Activity)target).RawPayload = value is string raw ? JsonDocument.Parse(raw) : null;
            }
            // Missing data must never silently acquire new GUIDs, dates or defaults.
            foreach (var property in info.Properties)
                property.IsRequired = info.Type != typeof(Activity) ||
                    property.Name is not ("fitArchive" or "fitHash" or "commune");
        });
        return new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = resolver,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            RespectNullableAnnotations = true,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        };
    }

    internal static byte[] Encode<T>(T value)
    {
        using var buffer = new RecordBuffer();
        try
        {
            JsonSerializer.Serialize(buffer, value, Options);
            return buffer.ToArray();
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new InvalidDataException("Invalid source record.");
        }
    }

    internal static T Decode<T>(ReadOnlySpan<byte> json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidDataException("Null record.");
        }
        catch (JsonException)
        {
            // Parsing errors may include fragments of private records.
            throw new InvalidDataException("Invalid backup record.");
        }
    }

    private sealed class RecordBuffer : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Position + count > EncryptedFrames.MaxRecordBytes)
                throw new InvalidDataException("Record too large.");
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Position + buffer.Length > EncryptedFrames.MaxRecordBytes)
                throw new InvalidDataException("Record too large.");
            base.Write(buffer);
        }
    }
}

internal sealed class Inventory(BackupManifest manifest)
{
    private readonly HashSet<Guid> ids = [];
    private readonly HashSet<string> fits = [];
    private int activities;
    private int measurements;

    internal void Add(Activity item)
    {
        if (++activities > manifest.Activities || item is null || item.Id == Guid.Empty || !ids.Add(item.Id) ||
            item.Date == default || item.CreatedAt.Kind == DateTimeKind.Local || item.UpdatedAt.Kind == DateTimeKind.Local ||
            item.Running is { } run && (run.ActivityId != item.Id || run.Laps is null ||
                run.Laps.Any(lap => lap is null || lap.ActivityId != item.Id)) ||
            item.Walking is { } walk && walk.ActivityId != item.Id ||
            item.Exercises is null)
            throw new InvalidDataException("Invalid or duplicate activity.");

        if (item.FitHash != null || item.FitArchive != null)
        {
            if (item.Type != ActivityType.Running || item.Running is null ||
                item.FitHash is not string hash || !FitSeries.ValidHash(hash) || !fits.Add(hash) ||
                item.FitArchive is null || Math.Abs(FitSeries.Read(item.FitArchive).TimerMs / 1000d - item.DurationSeconds) > 0.5)
                throw new InvalidDataException("Incomplete or duplicate FIT.");
        }
        var children = new HashSet<Guid>();
        foreach (var exercise in item.Exercises)
        {
            if (exercise is null || exercise.Id == Guid.Empty || !children.Add(exercise.Id) ||
                exercise.ActivityId != item.Id || exercise.Sets is null ||
                exercise.Sets.Any(set => set is null || set.StrengthExerciseId != exercise.Id ||
                    set.Id == Guid.Empty || !children.Add(set.Id)))
                throw new InvalidDataException("Invalid exercise or set.");
        }
    }

    internal void Add(BodyMeasurement item)
    {
        if (++measurements > manifest.Measurements || item is null || item.Id == Guid.Empty ||
            item.Date == default || !ids.Add(item.Id))
            throw new InvalidDataException("Invalid or duplicate measurement.");
    }

    internal void Complete()
    {
        if (activities != manifest.Activities || measurements != manifest.Measurements)
            throw new InvalidDataException("Record counts differ from manifest.");
    }
}
