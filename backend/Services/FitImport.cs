using Progress.Api.Models;

namespace Progress.Api.Services;

public sealed record FitImport(string Hash, string Sport, DateOnly Date, Guid? TargetId,
    string? Commune, string? Notes, RunningDetails Summary, FitSeries Series)
{
    public int Duration => (int)Math.Round(Series.TimerMs / 1000d, MidpointRounding.AwayFromZero);

    public string Prepare()
    {
        if (Summary is null || Series is null || !FitSeries.ValidHash(Hash) || Sport != "running" || Date == default || TargetId == Guid.Empty ||
            Commune?.Length > 100 || Commune?.Any(char.IsControl) == true ||
            Notes?.Length > 10000 || Notes?.Contains('\0') == true ||
            Summary.Laps is null || Summary.Laps.Count > 2000 ||
            Summary.Laps.Any(x => x is null) || Summary.TotalDurationSeconds != Duration ||
            Summary.DistanceKm is < 0 or > 1000 || Summary.AverageHeartRate > 254 || Summary.MaxHeartRate > 254 ||
            Summary.AverageCadence > 512 || Summary.MaxCadence > 512 ||
            Summary.AveragePowerWatts > 65534 || Summary.MaxPowerWatts > 65534 ||
            Summary.Laps.Select(l => l.LapNumber).Distinct().Count() != Summary.Laps.Count)
            throw new InvalidDataException("Invalid FIT import.");

        var data = Series.Compress();
        if (data.Length > FitSeries.MaxEncoded) throw new BadHttpRequestException("FIT demasiado grande.", 413);
        return data;
    }

    // Copy only known, measured values. EF tracks the existing lap keys, so
    // update matching rows in place rather than attaching duplicate entities.
    public void Merge(Activity activity)
    {
        if (activity.Type != ActivityType.Running || activity.FitHash != null ||
            TargetId is Guid target && target != activity.Id)
            throw new InvalidOperationException("FIT target conflict.");
        var running = activity.Running ??= new() { ActivityId = activity.Id };
        foreach (var field in typeof(RunningDetails).GetProperties())
            if (Nullable.GetUnderlyingType(field.PropertyType) != null && field.GetValue(Summary) is { } measured)
                field.SetValue(running, measured);
        if (Summary.Laps.Count != 0)
        {
            var existing = running.Laps.ToDictionary(l => l.LapNumber);
            running.Laps = Summary.Laps.Select(l =>
            {
                var lap = existing.GetValueOrDefault(l.LapNumber) ??
                    new RunningLap { ActivityId = activity.Id, LapNumber = l.LapNumber };
                lap.DistanceKm = l.DistanceKm ?? lap.DistanceKm;
                lap.DurationSeconds = l.DurationSeconds ?? lap.DurationSeconds;
                lap.AveragePaceSecondsPerKm = l.AveragePaceSecondsPerKm ?? lap.AveragePaceSecondsPerKm;
                return lap;
            }).ToList();
        }
        activity.DurationSeconds = Duration;
        activity.FitHash = Hash;
        if (!string.IsNullOrWhiteSpace(Commune)) activity.Commune = Commune.Trim();
        if (TargetId == null) activity.Notes = Notes;
        activity.UpdatedAt = DateTime.UtcNow;
        var errors = RequestValidation.Validate(new DTOs.CreateActivityRequest(activity.Date, activity.Type, Duration, activity.Notes,
            activity.Mood, activity.Energy, activity.Rpe, activity.SubjectiveNotes, null, running, null));
        if (errors.Count != 0) throw new InvalidDataException("Inconsistent running metrics.");
    }
}
