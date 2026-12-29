namespace Progress.Api.Analytics;

internal sealed record AnalysisReport(AnalysisPeriod Period, Volume Totals, SportVolume[] Sports,
    Week[] Weeks, TrainingSummary Training, Endurance Endurance, StrengthSummary Strength,
    Coverage[] Coverage, Insight[] Insights, string[] Highlights, string[] Limitations, FitReport? Fit);

internal static class AnalysisEngine
{
    public static AnalysisReport Calculate(AnalysisData data, IReadOnlyList<StrengthRow>? strength = null)
    {
        var training = TrainingMetrics.Calculate(data);
        var endurance = RunningMetrics.Calculate(data);
        var lifting = StrengthMetrics.Calculate(data, strength);
        Relationships.Add(data);
        var insights = Prioritize(data.Insights);
        return new(data.Period, Volume.Of(data.Selected), AnalysisData.BySport(data.Selected),
            data.Weeks, training, endurance, lifting, data.Coverage.ToArray(), insights,
            data.Selected.Length == 0 ? [] : insights.Where(x => x.Value != null || x.Evidence.Length > 0).DistinctBy(x => x.Topic)
                .Take(4).Select(x => x.Code).ToArray(),
            ["Los días sin actividad registrada no confirman descanso. Las asociaciones no demuestran causalidad.",
             "Las muestras corresponden al historial personal disponible. Un cambio poco claro no demuestra estancamiento."], FitReport.Build(data));
    }

    private static Insight[] Prioritize(IEnumerable<Insight> insights)
    {
        static int Priority(Insight i) => i.Topic switch
        {
            "load" or "gap" => 0, "aerobic" or "endurance" => 1,
            "volume" or "strength" => 2, "technique" => 3, _ => 4
        };
        return insights.OrderBy(x => x.Status == Finding.Insufficient)
            .ThenBy(Priority)
            .ThenByDescending(x => x.Samples.Min(s => s.Valid / (double)Math.Max(1, s.Available)))
            .ThenByDescending(x => x.Sensitivity?.Agreement ?? 0)
            .ThenByDescending(x => Math.Abs(x.ChangePercent ?? 0))
            .ThenByDescending(x => x.Evidence.Max(e => (DateOnly?)e.Date))
            .ThenBy(x => x.Code, StringComparer.Ordinal).ToArray();
    }
}
