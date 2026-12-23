namespace Progress.Api.Analytics;

internal sealed record Spread(double Median, double Q1, double Q3, double? Iqr, double? Mad, int Outliers);
internal sealed record Direction(double Value, double Agreement, bool Stable);

internal static class Statistics
{
    public static double? Finite(double value) => double.IsFinite(value) ? value : null;
    public static double? Sum(IEnumerable<double?> values)
    {
        double? sum = null;
        foreach (var value in values)
            if (value.HasValue) sum = (sum ?? 0) + value.Value;
        return sum.HasValue ? Finite(sum.Value) : null;
    }

    public static double? Percent(double? change, double? baseline) =>
        baseline > 0 && change.HasValue ? Finite(change.Value / baseline.Value * 100) : null;

    // Linear interpolation at (n-1)p. Weighted endpoints avoid overflow in b-a.
    private static double Quantile(double[] sorted, double p)
    {
        var pos = (sorted.Length - 1) * p;
        var i = (int)pos;
        var fraction = pos - i;
        return fraction == 0 ? sorted[i] : sorted[i] * (1 - fraction) + sorted[i + 1] * fraction;
    }

    public static double? Median(IEnumerable<double> values)
    {
        var sorted = values.Where(double.IsFinite).Order().ToArray();
        return sorted.Length == 0 ? null : Quantile(sorted, .5);
    }

    public static Spread? Describe(IEnumerable<double> values, AnalyticsOptions options)
    {
        var sorted = values.Where(double.IsFinite).Order().ToArray();
        if (sorted.Length == 0) return null;
        var q1 = Quantile(sorted, .25);
        var q3 = Quantile(sorted, .75);
        var median = Quantile(sorted, .5);
        var margin = (q3 - q1) * options.OutlierFactor;
        var deviations = sorted.Select(v => Math.Abs(v - median)).Order().ToArray();
        return new(median, q1, q3, Finite(q3 - q1), Finite(Quantile(deviations, .5)),
            sorted.Count(v => v < q1 - margin || v > q3 + margin));
    }

    // Removing the smallest or largest value gives both extremes of all leave-one-out medians.
    public static (double Low, double High)? Bounds(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        if (sorted.Length < 2) return null;
        return (Quantile(sorted[..^1], .5), Quantile(sorted[1..], .5));
    }

    public static Direction? Differences(double[] values)
    {
        if (Median(values) is not double median) return null;
        var sign = Math.Sign(median);
        return new(median, values.Count(x => Math.Sign(x) == sign) / (double)values.Length,
            Bounds(values) is { } b && Math.Sign(b.Low) == sign && Math.Sign(b.High) == sign);
    }

    public static bool StableContrast(double[] previous, double[] recent, double change)
    {
        if (Bounds(previous) is not { } a || Bounds(recent) is not { } b) return false;
        return change > 0 ? b.Low > a.High : change < 0 && b.High < a.Low;
    }

    // Only call on weekly points (at most 52). Missing weeks keep their distance.
    public static Direction? TheilSen((DateOnly Week, double Value)[] points)
    {
        if (points.Length < 2) return null;
        var slopes = new List<(int A, int B, double Value)>();
        for (var i = 0; i < points.Length; i++)
        for (var j = i + 1; j < points.Length; j++)
        {
            var days = points[j].Week.DayNumber - points[i].Week.DayNumber;
            if (days > 0 && Finite((points[j].Value - points[i].Value) / days * 7) is double slope)
                slopes.Add((i, j, slope));
        }
        if (Median(slopes.Select(s => s.Value)) is not double value) return null;
        var sign = Math.Sign(value);
        var stable = Enumerable.Range(0, points.Length).All(i =>
            Median(slopes.Where(s => s.A != i && s.B != i).Select(s => s.Value)) is double v && Math.Sign(v) == sign);
        return new(value, slopes.Count(s => Math.Sign(s.Value) == sign) / (double)slopes.Count, stable);
    }

    public static double? Spearman(IReadOnlyList<(double X, double Y)> pairs)
    {
        if (pairs.Count < 2) return null;
        double[] CenteredRanks(Func<(double X, double Y), double> select)
        {
            var ordered = pairs.Select((p, i) => (Value: select(p), Index: i)).OrderBy(p => p.Value).ToArray();
            var ranks = new double[pairs.Count];
            for (int i = 0, end; i < ordered.Length; i = end)
            {
                end = i + 1;
                while (end < ordered.Length && ordered[i].Value == ordered[end].Value) end++;
                var rank = (i + end - ordered.Length) / 2d;
                for (var j = i; j < end; j++) ranks[ordered[j].Index] = rank;
            }
            return ranks;
        }
        var x = CenteredRanks(p => p.X);
        var y = CenteredRanks(p => p.Y);
        var norm = Math.Sqrt(x.Sum(v => v * v) * y.Sum(v => v * v));
        return norm == 0 ? null : Math.Clamp(x.Zip(y, (a, b) => a * b).Sum() / norm, -1, 1);
    }
}
