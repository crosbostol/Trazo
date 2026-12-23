using Microsoft.Extensions.Options;
using Progress.Api.Models;

namespace Progress.Api.Analytics;

internal sealed class AnalyticsService(IAnalyticsSource source, IOptions<AnalyticsOptions> config,
    TimeProvider clock, IConfiguration configuration)
{
    public AnalyticsOptions Options => config.Value;
    public DateOnly Today => AnalysisPeriod.Today(clock,
        TimeZoneInfo.FindSystemTimeZoneById(configuration["Dashboard:TimeZone"] ?? "America/Santiago"));

    // Request-scoped, for controlled measurements only. No activity data or charges logged.
    internal ReadMetrics Reads { get; } = new();

    public async Task<AnalysisReport> Analyze(AnalysisPeriod period, bool includeStrength, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var range = new DateRange(period.ContextFrom, period.Selected.To);
        var rows = await Reads.Collect(source.Activities(range, ct), AnalyticsOptions.MaxSessions, ct);
        var data = new AnalysisData(period, Options, rows, ct);
        List<StrengthRow>? sets = null;
        if (includeStrength)
        {
            sets = data.Selected.Any(x => x.Type == ActivityType.Strength)
                ? await Reads.Collect(source.Strength(period.Selected, ct), AnalyticsOptions.MaxSets, ct)
                : [];
        }
        ct.ThrowIfCancellationRequested();
        return AnalysisEngine.Calculate(data, sets);
    }
}
