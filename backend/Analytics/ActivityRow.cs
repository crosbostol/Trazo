using Progress.Api.Models;
using static Progress.Api.Analytics.Statistics;

namespace Progress.Api.Analytics;

// Session summaries only. Older rows have no derived FIT measurements.
internal sealed record ActivityRow
{
    public FitMetrics? FitMetrics { get; init; }
    public bool HasFit { get; init; }
    public Guid Id { get; init; }
    public DateOnly Date { get; init; }
    public ActivityType Type { get; init; }
    public int DurationSeconds { get; init; }
    public int? Energy { get; init; }
    public int? Mood { get; init; }
    public int? Rpe { get; init; }
    public double? DistanceKm { get; init; }
    public double? TrainingLoad { get; init; }
    public double? Pace { get; init; }
    public int? HeartRate { get; init; }
    public double? Ascent { get; init; }
    public int? RunningSeconds { get; init; }
    public int? WalkingSeconds { get; init; }
    public int? TotalSeconds { get; init; }
    public int? MovingSeconds { get; init; }
    public int? Cadence { get; init; }
    public int? Power { get; init; }
    public double? Stride { get; init; }
    public int? RecoveryHeartRate { get; init; }

    public double Minutes => DurationSeconds / 60d;
    public double? Load => Rpe is >= 1 and <= 10 && DurationSeconds > 0 ? Minutes * Rpe : null;
    public double? Climb => DistanceKm > 0 && Ascent >= 0 ? Finite(Ascent.Value / DistanceKm.Value) : null;
    public int Total => TotalSeconds ?? DurationSeconds;
    public bool Classified => RunningSeconds >= 0 && WalkingSeconds >= 0 && (long)RunningSeconds + WalkingSeconds <= Total;
    public double? RunFraction => Total > 0 && RunningSeconds >= 0 && RunningSeconds <= Total
        ? RunningSeconds / (double)Total : null;
    public double? Efficiency(AnalyticsOptions o)
    {
        // Never mix moving pace with whole-session HR. Require interval consistency.
        if (Pace is not > 0 || HeartRate is not > 0 || DistanceKm is not > 0 || Total != DurationSeconds ||
            Math.Abs(Pace.Value * DistanceKm.Value - Total) > o.IntervalTolerance * Total) return null;
        return Finite(60000d / Pace.Value / HeartRate.Value);
    }

    public Evidence Reference(double? value = null) => new(Id, Date, value);
}

internal sealed record Coverage(string Field, int Valid, int Total);

internal sealed record Volume(int Sessions, int ActiveDays, double Minutes, double? Km,
    double? PerceivedLoad, int WithRpe, double? GarminLoad, int WithGarmin)
{
    public static Volume Of(ActivityRow[] rows) => new(rows.Length, rows.Select(x => x.Date).Distinct().Count(),
        rows.Sum(x => (double)x.DurationSeconds) / 60, Sum(rows.Select(x => x.DistanceKm)),
        Sum(rows.Select(x => x.Load)), rows.Count(x => x.Load != null),
        Sum(rows.Select(x => x.TrainingLoad)), rows.Count(x => x.TrainingLoad != null));
}
internal sealed record SportVolume(ActivityType Type, Volume Totals);
internal sealed record Week(DateRange Range, Volume Totals, SportVolume[] Sports, double? MedianPace,
    double? MedianHeartRate, double? LongestKm, int StrengthSessions);

internal sealed class AnalysisData
{
    public AnalysisPeriod Period { get; }
    public AnalyticsOptions Options { get; }
    public ActivityRow[] History { get; }
    public ActivityRow[] Selected { get; }
    public ActivityRow[] Runs { get; }
    public Week[] Weeks { get; }
    public List<Insight> Insights { get; } = [];
    public List<Coverage> Coverage { get; } = [];
    public CancellationToken Cancellation { get; }

    public AnalysisData(AnalysisPeriod period, AnalyticsOptions options, IEnumerable<ActivityRow> rows,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        Period = period;
        Options = options;
        Cancellation = cancellation;
        History = rows.Where(a => a.Date >= period.ContextFrom && a.Date <= period.Selected.To)
            .OrderBy(a => a.Date).ThenBy(a => a.Id).ToArray();
        Selected = History.Where(a => period.Selected.Contains(a.Date)).ToArray();
        Runs = Selected.Where(x => x.Type == ActivityType.Running).ToArray();
        Weeks = Calendar().ToArray();
        Cover("duration", Selected, x => x.DurationSeconds > 0);
        Cover("energy", Selected, x => x.Energy != null);
        Cover("mood", Selected, x => x.Mood != null);
        Cover("rpe", Selected, x => x.Load != null);
        var measured = Selected.Where(x => x.Type is ActivityType.Running or ActivityType.Walking).ToArray();
        Cover("garminLoad", measured, x => x.TrainingLoad != null);
        Cover("walkingDistance", measured.Where(x => x.Type == ActivityType.Walking).ToArray(), x => x.DistanceKm > 0);
    }

    public void Cover(string field, ActivityRow[] rows, Func<ActivityRow, bool> predicate) =>
        Coverage.Add(new(field, rows.Count(predicate), rows.Length));

    public static SportVolume[] BySport(ActivityRow[] rows) => rows.GroupBy(x => x.Type).OrderBy(g => g.Key)
        .Select(g => new SportVolume(g.Key, Volume.Of(g.ToArray()))).ToArray();

    private IEnumerable<Week> Calendar()
    {
        var groups = Selected.ToLookup(x => AnalysisPeriod.Monday(x.Date));
        var range = Period.Selected;
        for (var day = AnalysisPeriod.Monday(range.From); day <= range.To; day = day.AddDays(7))
        {
            var bounds = new DateRange(day < range.From ? range.From : day,
                day.AddDays(6) > range.To ? range.To : day.AddDays(6));
            var rows = groups[day].ToArray();
            var runs = rows.Where(x => x.Type == ActivityType.Running).ToArray();
            yield return new(bounds, Volume.Of(rows), BySport(rows),
                Median(runs.Where(x => x.Pace > 0).Select(x => x.Pace!.Value)),
                Median(runs.Where(x => x.HeartRate > 0).Select(x => (double)x.HeartRate!.Value)),
                runs.Max(x => x.DistanceKm), rows.Count(x => x.Type == ActivityType.Strength));
        }
    }
}
