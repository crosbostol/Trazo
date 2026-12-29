using Progress.Api.Models;

namespace Progress.Api.Analytics;

internal sealed record FitTrend(int Valid, Evidence? Latest, Evidence? Best, Insight Trend);
internal sealed record ZoneTotals(int[] Bounds, long[] TimeMs, long BelowMs, long TimerMs, int Compatible, int Changed);
internal sealed record EffortSession(Evidence Run, Effort[] Efforts, Consistency? Regularity);
internal sealed record FitReport(int Sessions, int Pending, Evidence? Efficiency, FitTrend Continuous,
    FitTrend Drift, Drift? Halves, FitTrend Recovery, FitTrend Regularity, EffortSession? Intervals,
    ZoneTotals? Zones, int MinimumDriftSeconds, int RecoverySeconds)
{
    public static FitReport? Build(AnalysisData data)
    {
        var linked = data.Runs.Where(r => r.HasFit).ToArray();
        if (linked.Length == 0) return null;
        var rows = linked.Where(r => r.FitMetrics?.Version == FitMetrics.Current).ToArray();
        FitTrend Measure(string code, string title, string unit, string criteria, Func<FitMetrics, double?> metric)
        {
            var values = rows.Select(r => r.Reference(metric(r.FitMetrics!))).Where(x => x.Value.HasValue).ToArray();
            var trend = Trends.Weekly(data, "fit." + code, "fit", title, unit, criteria, linked.Length, values);
            return new(values.Length, values.LastOrDefault(), code == "continuous" ? values.MaxBy(x => x.Value) : null, trend);
        }
        var continuous = Measure("continuous", "Carrera continua", "s", "Mayor tramo sin caminar, parar ni perder muestras.",
            m => m.LongestSeconds);
        var drift = Measure("drift", "Deriva cardíaca", "ppm",
            $"Pulso medio de la segunda mitad menos la primera. Minutos con ritmos dentro de {AnalyticsOptions.DriftPaceTolerance} s/km y pendientes dentro de {AnalyticsOptions.DriftGradeTolerance} punto porcentual.",
            m => m.Drift is { } d ? d.Second - d.First : null);
        var recovery = Measure("recovery", "Recuperación", "ppm", "Mediana de las caídas de pulso por carrera.",
            m => Statistics.Median(m.Efforts.Where(e => e.Drop.HasValue).Select(e => (double)e.Drop!.Value)));
        var regularity = Measure("regularity", "Regularidad", "%", "Rango de los piques equivalentes dividido por la mediana.",
            m => m.Regularity?.SpreadPercent);
        var intervals = rows.LastOrDefault(r => r.FitMetrics!.Efforts.Length != 0);
        var zones = rows.Select(r => r.FitMetrics!).Where(m => m.Zones != null).ToArray();
        ZoneTotals? totals = null;
        if (zones.LastOrDefault()?.Zones is FitZones reference)
        {
            var compatible = zones.Where(m => reference.LowerBounds.SequenceEqual(m.Zones!.LowerBounds)).ToArray();
            var sums = new long[reference.TimeMs.Length];
            foreach (var m in compatible)
                for (var i = 0; i < sums.Length; i++) sums[i] += m.Zones!.TimeMs[i];
            totals = new(reference.LowerBounds, sums, compatible.Sum(m => (long)m.Zones!.BelowMs),
                compatible.Sum(m => (long)m.TimerMs), compatible.Length, zones.Length - compatible.Length);
        }
        return new(linked.Length, linked.Length - rows.Length,
            data.Runs.Select(r => r.Reference(r.Efficiency(data.Options))).LastOrDefault(x => x.Value > 0),
            continuous, drift, rows.LastOrDefault(r => r.FitMetrics!.Drift != null)?.FitMetrics?.Drift,
            recovery, regularity, intervals == null ? null :
                new(intervals.Reference(), intervals.FitMetrics!.Efforts, intervals.FitMetrics.Regularity),
            totals, AnalyticsOptions.DriftMinimumSeconds, AnalyticsOptions.RecoverySeconds);
    }
}
