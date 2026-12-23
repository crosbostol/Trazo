using static Progress.Api.Analytics.Statistics;

namespace Progress.Api.Analytics;

internal static class RunningPairs
{
    public static void Add(AnalysisData data)
    {
        var o = data.Options;
        Compare(data, "pace", "Ritmo a FC similar", "s/km", r => r.Pace, r => r.HeartRate, o.HeartTolerance, "ppm", true);
        Compare(data, "heartRate", "FC a ritmo similar", "ppm", r => r.HeartRate, r => r.Pace, o.PaceTolerance, "s/km", true);
        Compare(data, "cadence", "Cadencia a ritmo similar", "pasos/min", r => r.Cadence, r => r.Pace, o.PaceTolerance, "s/km");
        Compare(data, "stride", "Zancada a ritmo similar", "m", r => r.Stride, r => r.Pace, o.PaceTolerance, "s/km");
        Compare(data, "power", "Potencia a ritmo similar", "W", r => r.Power, r => r.Pace, o.PaceTolerance, "s/km");
    }

    private static void Compare(AnalysisData data, string code, string title, string unit,
        Func<ActivityRow, double?> metric, Func<ActivityRow, double?> control, double tolerance,
        string controlUnit, bool aerobic = false)
    {
        var o = data.Options;
        var earlier = data.Runs.Where(x => data.Period.Previous?.Contains(x.Date) == true).ToArray();
        var later = data.Runs.Where(x => data.Period.Recent?.Contains(x.Date) == true).ToArray();
        bool Eligible(ActivityRow x) => metric(x) > 0 && control(x) > 0 && x.DistanceKm > 0;
        var index = new SortedSet<(double Key, int Index)>();
        for (var i = 0; i < earlier.Length; i++)
            if (Eligible(earlier[i])) index.Add((control(earlier[i])!.Value, i));

        var pairs = new List<Evidence>();
        var optionalMissing = false;
        var truncated = false;
        var crossesSeason = false;
        foreach (var current in later.Where(Eligible))
        {
            data.Cancellation.ThrowIfCancellationRequested();
            var value = control(current)!.Value;
            var best = -1;
            var bestScore = double.PositiveInfinity;
            // Enumerate from both sides of the target. Never scan the whole history per run.
            void Consider(IEnumerable<(double Key, int Index)> candidates)
            {
                var inspected = 0;
                foreach (var (key, i) in candidates)
                {
                    if (++inspected > AnalyticsOptions.CandidateLimit) { truncated = true; break; }
                    var previous = earlier[i];
                    if (!Comparability.Similar(previous, current, o)) continue;
                    var score = Math.Abs(value - key) / Math.Max(1, tolerance) +
                        Math.Abs(previous.DistanceKm!.Value / current.DistanceKm!.Value - 1) +
                        Math.Abs((double)previous.DurationSeconds / current.DurationSeconds - 1);
                    if (score < bestScore) { bestScore = score; best = i; }
                }
            }
            Consider(index.GetViewBetween((value, 0), (value + tolerance, int.MaxValue)));
            Consider(index.GetViewBetween((value - tolerance, -1), (value, -1)).Reverse());
            if (best < 0) continue;
            var match = earlier[best];
            index.Remove((control(match)!.Value, best));
            optionalMissing |= Missing(match) || Missing(current);
            crossesSeason |= match.Date.Month % 12 / 3 != current.Date.Month % 12 / 3;
            pairs.Add(new(current.Id, current.Date, metric(current), match.Id, match.Date, metric(match)));
        }

        static bool Missing(ActivityRow r) => r.Rpe == null || r.Climb == null || r.RunFraction == null;
        var limitations = new List<string> { "Intención, clima y sensores sin controlar. Puede haber dependencia entre sesiones." };
        if (optionalMissing) limitations.Add("Faltan controles de desnivel, RPE o fracción corriendo en algunos pares.");
        if (crossesSeason) limitations.Add("Algunos pares corresponden a estaciones diferentes.");
        if (truncated) limitations.Add("Búsqueda acotada por densidad. Podrían existir otros emparejamientos.");
        var differences = pairs.Select(p => p.Value!.Value - p.ComparedValue!.Value).ToArray();
        var spread = pairs.Count >= o.Descriptive ? Describe(differences, o) : null;
        var direction = pairs.Count >= o.Pairs ? Differences(differences) : null;
        var result = !Trends.Clear(direction, o) ? Finding.Unclear : !aerobic ? Finding.Observed :
            direction!.Value < 0 ? Finding.Favorable : Finding.Review;
        var reference = spread == null ? null : Median(pairs.Select(x => x.ComparedValue!.Value));
        var margin = spread?.Iqr * o.OutlierFactor;
        var evidence = pairs.Zip(differences, (p, d) => p with
        {
            Outlier = d < spread?.Q1 - margin || d > spread?.Q3 + margin
        }).OrderByDescending(p => p.Outlier).ThenByDescending(p => p.Date).Take(AnalyticsOptions.EvidenceLimit).ToArray();
        data.Insights.Add(new($"run.{code}", aerobic ? "aerobic" : "technique", title, unit,
            "Mediana de diferencias reciente menos anterior. Cada carrera participa una vez por métrica.",
            $"Control ±{tolerance} {controlUnit}. " + Comparability.Criteria(o),
            [new("pares", Math.Min(earlier.Length, later.Length), pairs.Count, o.Pairs)], evidence)
        {
            Value = spread == null ? null : Median(pairs.Select(x => x.Value!.Value)), Baseline = reference,
            Distribution = spread, Difference = spread?.Median, ChangePercent = Percent(spread?.Median, reference),
            TimeCoverage = [TimeCoverage.Of("anterior", pairs.Select(p => p.ComparedDate!.Value), o),
                TimeCoverage.Of("reciente", pairs.Select(p => p.Date), o)],
            Sensitivity = direction, Result = result, Limitations = limitations.ToArray(),
            Blocker = pairs.Count == 0 && data.Runs.Length > 0 ? "Faltan sesiones comparables en ambas ventanas." : null
        });
    }
}
