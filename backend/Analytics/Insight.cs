namespace Progress.Api.Analytics;

internal enum Finding { Favorable, Review, Unclear, Observed, Insufficient }

internal sealed record Sample(string Unit, int Available, int Valid, int Minimum)
{
    public int Missing => Math.Max(0, Minimum - Valid);
    public int Excluded => Available - Valid;
}

internal sealed record TimeCoverage(string Group, int Days, int Weeks, int MinimumDays)
{
    public int MissingDays => Math.Max(0, MinimumDays - Days);

    public static TimeCoverage Of(string group, IEnumerable<DateOnly> dates, AnalyticsOptions o)
    {
        var days = dates.ToHashSet();
        return new(group, days.Count, days.Select(AnalysisPeriod.Monday).Distinct().Count(), o.ComparisonDays);
    }
}

internal sealed record WeeklyValue(DateOnly Monday, int Sessions, double Value);

internal sealed record Evidence(Guid Id, DateOnly Date, double? Value = null, Guid? ComparedWith = null,
    DateOnly? ComparedDate = null, double? ComparedValue = null, bool Outlier = false);

internal sealed record Insight(string Code, string Topic, string Title, string Unit, string Method,
    string Criteria, Sample[] Samples, Evidence[] Evidence)
{
    public double? Value { get; init; }
    public double? Baseline { get; init; }
    public double? Difference { get; init; }
    public double? ChangePercent { get; init; }
    public Spread? Distribution { get; init; }
    public Spread? ReferenceDistribution { get; init; }
    public Direction? Sensitivity { get; init; }
    public string[] Limitations { get; init; } = [];
    public TimeCoverage[] TimeCoverage { get; init; } = [];
    public WeeklyValue[] WeeklyValues { get; init; } = [];
    public string? Blocker
    {
        get => field ?? (Samples.All(x => x.Missing == 0) && TimeCoverage.Any(t => t.MissingDays > 0)
            ? "Las observaciones se concentran en muy pocos días." : null);
        init;
    }
    public string Interpretation => InterpretationText.For(this);
    [System.Text.Json.Serialization.JsonIgnore]
    public Finding Result { get; init; } = Finding.Observed;
    public Finding Status => Blocker != null || Samples.Any(s => s.Missing > 0) ? Finding.Insufficient : Result;
}
