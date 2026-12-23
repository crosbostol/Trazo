namespace Progress.Api.Analytics;

internal sealed record AnalysisPage<T>(IReadOnlyCollection<T> Rows, double? RequestCharge = null);

internal interface IAnalyticsSource
{
    IAsyncEnumerable<AnalysisPage<ActivityRow>> Activities(DateRange range, CancellationToken ct);
    IAsyncEnumerable<AnalysisPage<StrengthRow>> Strength(DateRange range, CancellationToken ct);
}

internal sealed class AnalysisTooLargeException : Exception;

internal sealed class ReadMetrics
{
    public int Pages { get; private set; }
    public double? RequestCharge { get; private set; }

    public async Task<List<T>> Collect<T>(IAsyncEnumerable<AnalysisPage<T>> source, int limit, CancellationToken ct)
    {
        var rows = new List<T>();
        await foreach (var page in source.WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            Pages++;
            if (page.RequestCharge.HasValue) RequestCharge = (RequestCharge ?? 0) + page.RequestCharge;
            if (page.Rows.Count > limit - rows.Count) throw new AnalysisTooLargeException();
            rows.AddRange(page.Rows);
        }
        return rows;
    }
}
