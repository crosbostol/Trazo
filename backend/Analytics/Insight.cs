namespace Progress.Api.Analytics;

internal enum Finding { Favorable, Review, Unclear, Observed, Insufficient }

internal sealed record Sample(string Unit, int Available, int Valid, int Minimum)
{
    public int Missing => Math.Max(0, Minimum - Valid);
    public int Excluded => Available - Valid;
}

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
    public string? Blocker { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Finding Result { get; init; } = Finding.Observed;
    public Finding Status => Blocker != null || Samples.Any(s => s.Missing > 0) ? Finding.Insufficient : Result;
}
