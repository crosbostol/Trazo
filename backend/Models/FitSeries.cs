using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Progress.Api.Models;

// Parallel columns keep units explicit and missing samples distinct from zeros.
// Times are elapsed seconds from session start, including pauses.
public sealed record FitSegment(int Start, int End, string Kind, int? TimerMs);
public sealed record FitLap(int Start, int End, int TimerMs, int? DistanceCm,
    int? AvgBpm, int? MaxBpm, int? AvgWatts, int? Step, string? Intensity);
public sealed record FitZones(int[] LowerBounds, int[] TimeMs, int BelowMs);
public sealed record FitSeries(int Version, int TimerMs, int ElapsedSeconds,
    int[] Seconds, int?[] DistanceCm, int?[] SpeedMmS, int?[] AltitudeDm, int?[] Bpm,
    int?[] Cadence128, int?[] Watts, int?[] Field90, FitSegment[] Segments,
    FitLap[] Laps, int[] PauseEdges, FitZones? HeartZones, FitZones? PowerZones)
{
    public const int MaxSeconds = 86400;
    public const int MaxBytes = 6_000_000;
    public const int MaxEncoded = 1_500_000;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static bool ValidHash(string? hash) =>
        hash is { Length: 64 } && hash.All(char.IsAsciiHexDigitLower);

    public void Validate()
    {
        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Invalid FIT data.");
        }
        Require(Version == 1 && TimerMs is >= 500 and <= MaxSeconds * 1000 &&
            ElapsedSeconds is > 0 and <= MaxSeconds && TimerMs <= ElapsedSeconds * 1000 + 1000 &&
            Seconds.Length is > 0 and <= MaxSeconds + 1);
        void Column(int?[] values, int low, int high)
        {
            Require(values.Length == Seconds.Length && values.All(x => x is null || x >= low && x <= high));
        }
        Column(DistanceCm, 0, 100_000_000);
        Column(SpeedMmS, 0, 100_000);
        Column(AltitudeDm, -10000, 100000);
        Column(Bpm, 1, 254);
        Column(Cadence128, 0, 512 * 128);
        Column(Watts, 0, 65534);
        Column(Field90, -128, 127);
        int previous = -1;
        foreach (var t in Seconds)
        {
            Require(t > previous && t <= ElapsedSeconds);
            previous = t;
        }
        Require(PauseEdges.Length % 2 == 0);
        previous = -1;
        foreach (var t in PauseEdges)
        {
            Require(t > previous && t <= ElapsedSeconds);
            previous = t;
        }
        Require(Laps.Length <= 2000 && Segments.Length <= Seconds.Length + 1);
        bool Interval(int start, int end, int ms) => start >= 0 && end >= start && end <= ElapsedSeconds &&
            ms >= 0 && ms <= (end - start + 2) * 1000;
        previous = -1;
        foreach (var s in Segments)
        {
            if (s is null) throw new InvalidDataException("Missing movement segment.");
            Require(s.Start >= previous && Interval(s.Start, s.End, s.TimerMs ?? 0) &&
                s.Kind is "run" or "walk" or "stand");
            previous = s.Start;
        }
        previous = -1;
        foreach (var l in Laps)
        {
            if (l is null) throw new InvalidDataException("Missing lap.");
            Require(l.Start >= previous && Interval(l.Start, l.End, l.TimerMs)
                && l.DistanceCm is null or >= 0 and <= 100_000_000
                && l.AvgBpm is null or > 0 and <= 254 && l.MaxBpm is null or > 0 and <= 254
                && l.AvgWatts is null or >= 0 and <= 65534 && l.Step is null or >= 0 and <= 65535
                && l.Intensity is null or "active" or "rest" or "warmup" or "cooldown" or "recovery" or "interval");
            previous = l.Start;
        }
        foreach (var z in new[] { HeartZones, PowerZones })
        {
            if (z is null) continue;
            Require(z.LowerBounds.Length is > 0 and <= 20 && z.TimeMs.Length == z.LowerBounds.Length &&
                z.LowerBounds.All(x => x is > 0 and <= 65535) &&
                z.LowerBounds.SequenceEqual(z.LowerBounds.Distinct().Order()) &&
                z.BelowMs >= 0 && z.TimeMs.All(x => x >= 0) &&
                z.TimeMs.Sum(x => (long)x) + z.BelowMs <= TimerMs + 2000L);
        }
    }

    public string Compress()
    {
        Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("FIT too large.");
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true)) gzip.Write(bytes);
        return Convert.ToBase64String(output.ToArray());
    }

    public static FitSeries Read(string data)
    {
        if (data.Length > MaxEncoded) throw new InvalidDataException("FIT too large.");
        try
        {
            using var input = new MemoryStream(Convert.FromBase64String(data));
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[32768];
            int n;
            while ((n = gzip.Read(buffer)) > 0)
            {
                if (output.Length + n > MaxBytes) throw new InvalidDataException("FIT too large.");
                output.Write(buffer, 0, n);
            }
            var series = JsonSerializer.Deserialize<FitSeries>(output.ToArray(), Json)
                ?? throw new InvalidDataException("Missing FIT.");
            series.Validate();
            return series;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            throw new InvalidDataException("Unreadable FIT.");
        }
    }
}
