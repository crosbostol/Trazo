namespace Progress.Api.Analytics;

// Product criteria, not significance levels or medical cutoffs. See docs/analytics.md.
internal sealed record AnalyticsOptions
{
    public int Individual { get; init; } = 1;
    public int Descriptive { get; init; } = 3;
    public int TrendSessions { get; init; } = 6;
    public int TrendWeeks { get; init; } = 3;
    public int PerPeriod { get; init; } = 6;
    public int Pairs { get; init; } = 6;
    public int ComparisonDays { get; init; } = 2;
    public int Correlation { get; init; } = 20;
    public int PerGroup { get; init; } = 8;
    public int Episodes { get; init; } = 3;

    public int DefaultWeeks { get; init; } = 12;
    public int MaxWeeks { get; init; } = 52;
    public int LoadBlocks { get; init; } = 4;
    public int GapDays { get; init; } = 7;
    public int FollowUpDays { get; init; } = 7;
    public int PriorStrengthDays { get; init; } = 2;
    public int HeartTolerance { get; init; } = 5;
    public double PaceTolerance { get; init; } = 10;
    public double DistanceTolerance { get; init; } = .20;
    public double DurationTolerance { get; init; } = .25;
    public double ClimbTolerance { get; init; } = 5;
    public double RunFractionTolerance { get; init; } = .10;
    public int RpeTolerance { get; init; } = 2;
    public double LongRunKm { get; init; } = 10;
    public double IntervalTolerance { get; init; } = .02;
    public double OutlierFactor { get; init; } = 1.5;
    public double DirectionAgreement { get; init; } = 2.0 / 3;

    // Changing an import rule requires a new FitMetrics version.
    public const int RecoverySeconds = 60;
    public const int DriftMinimumSeconds = 600;
    public const int DriftBlockSeconds = 60;
    public const double DriftPaceTolerance = 10; // seconds/km
    public const double DriftGradeTolerance = 1; // percentage points
    public const int EquivalentTimeMs = 1000;
    public const double EquivalentDistanceFraction = .02;
    public const int MinimumEfforts = 2;

    public const int PageSize = 256;
    public const int MaxSessions = 12000;
    public const int MaxSets = 24000;
    public const int CandidateLimit = 64;
    public const int EvidenceLimit = 12;

    public bool IsValid() =>
        Individual == 1 && Descriptive >= 1 && TrendSessions >= 2 && TrendWeeks >= 3 &&
        ComparisonDays is >= 1 and <= 182 && PerPeriod >= Math.Max(2, Descriptive) &&
        Pairs >= Math.Max(2, Descriptive) && Correlation >= 3 && PerGroup >= Math.Max(2, Descriptive) && Episodes >= 2 &&
        DefaultWeeks >= 1 && DefaultWeeks <= MaxWeeks && MaxWeeks is >= 1 and <= 52 &&
        LoadBlocks is >= 2 and <= 12 && LoadBlocks >= Descriptive && GapDays is >= 1 and <= 90 && FollowUpDays is >= 1 and <= 90 &&
        PriorStrengthDays is >= 1 and <= 7 && HeartTolerance is >= 0 and <= 100 &&
        PaceTolerance is >= 0 and <= 600 && DistanceTolerance is >= 0 and <= 1 &&
        DurationTolerance is >= 0 and <= 1 && double.IsFinite(ClimbTolerance) && ClimbTolerance >= 0 &&
        RunFractionTolerance is >= 0 and <= 1 && RpeTolerance is >= 0 and <= 9 &&
        double.IsFinite(LongRunKm) && LongRunKm > 0 && IntervalTolerance is >= 0 and <= .1 &&
        OutlierFactor is > 0 and <= 10 && DirectionAgreement is > .5 and <= 1;
}
