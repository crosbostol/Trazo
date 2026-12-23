using Progress.Api.Models;
using static Progress.Api.Analytics.Statistics;

namespace Progress.Api.Analytics;

internal static class Relationships
{
    private sealed record Point(ActivityRow Row, double? X, double? Y);

    public static void Add(AnalysisData data)
    {
        var runs = data.Runs;
        var o = data.Options;
        var history = data.History.GroupBy(x => x.Date).ToArray();
        var prior = history.Zip(history.Skip(1), (a, b) => (b.Key, Days: b.Key.DayNumber - a.Key.DayNumber - 1))
            .ToDictionary(x => x.Key, x => x.Days);
        var strength = data.History.Where(x => x.Type == ActivityType.Strength).Select(x => x.Date.DayNumber).ToHashSet();

        void Run(string code, string title, Func<ActivityRow, double?> x, Func<ActivityRow, double?> y) =>
            Correlate(data, code, title, "Carreras con ambas variables registradas.", "carreras",
                runs.Select(r => new Point(r, x(r), y(r))).ToArray());

        static double? Pace(ActivityRow r) => r.Pace > 0 ? r.Pace : null;
        Run("energy", "Energía y ritmo (s/km)", r => r.Energy, Pace);
        Run("mood", "Ánimo y ritmo (s/km)", r => r.Mood, Pace);
        Run("heart", "RPE y FC media (ppm)", r => r.Rpe, r => r.HeartRate > 0 ? r.HeartRate : null);
        Run("climb", "Ascenso (m/km) y ritmo (s/km)", r => r.Climb, Pace);
        Run("gap", "Días sin registro previo y ritmo (s/km)",
            r => prior.TryGetValue(r.Date, out var days) ? days : null, Pace);
        Correlate(data, "duration", "Duración (min) y RPE", "Todos los deportes con RPE.", "sesiones",
            data.Selected.Select(r => new Point(r, r.Minutes, r.Rpe)).ToArray());

        var byWeek = runs.ToLookup(x => AnalysisPeriod.Monday(x.Date));
        var weeks = data.Weeks.Where(w => w.Range.Days == 7).ToArray();
        var points = new List<Point>();
        for (int i = 1; i < weeks.Length; i++)
        {
            var a = weeks[i - 1];
            var b = weeks[i];
            if (a.MedianPace != null && b.MedianPace != null)
                points.Add(new(byWeek[b.Range.From].First(r => r.Pace > 0), byWeek[a.Range.From].Count(),
                    b.MedianPace - a.MedianPace));
        }
        Correlate(data, "frequency", "Frecuencia de carrera y cambio de ritmo (s/km)",
            "Carreras en la semana previa y cambio de mediana de ritmo entre semanas completas consecutivas.",
            "transiciones semanales", points.ToArray(), Math.Max(0, weeks.Length - 1));
        bool FollowsStrength(ActivityRow run) => Enumerable.Range(1, o.PriorStrengthDays)
            .Any(day => strength.Contains(run.Date.DayNumber - day));
        Groups(data, runs, FollowsStrength);
    }

    private static void Correlate(AnalysisData data, string code, string title, string criteria, string unit,
        Point[] points, int? available = null)
    {
        data.Cancellation.ThrowIfCancellationRequested();
        var o = data.Options;
        var valid = points.Where(p => p.X.HasValue && p.Y.HasValue).ToArray();
        var pairs = valid.Select(p => (X: p.X!.Value, Y: p.Y!.Value)).ToArray();
        var ready = pairs.Length >= o.Correlation;
        var r = ready ? Spearman(pairs) : null;
        var stable = false;
        if (r is double rho && rho != 0)
        {
            // Bounded sensitivity check against the earliest and latest observations.
            stable = Spearman(pairs[1..]) is double a && Spearman(pairs[..^1]) is double b &&
                Math.Sign(a) == Math.Sign(rho) && Math.Sign(b) == Math.Sign(rho);
        }
        data.Insights.Add(new("relation." + code, "pattern", title, "ρ", "Spearman con rangos medios en empates.",
            criteria, [new(unit, available ?? points.Length, valid.Length, o.Correlation)],
            valid.TakeLast(AnalyticsOptions.EvidenceLimit).Select(p => p.Row.Reference(p.Y) with { ComparedValue = p.X }).ToArray())
        {
            TimeCoverage = [TimeCoverage.Of("período", valid.Select(p => p.Row.Date), o)],
            Value = r, Result = stable ? Finding.Observed : Finding.Unclear,
            Blocker = ready && !r.HasValue ? "Correlación indeterminada por falta de variación." : null,
            Distribution = pairs.Length >= o.Descriptive ? Describe(pairs.Select(p => p.Y), o) : null,
            ReferenceDistribution = pairs.Length >= o.Descriptive ? Describe(pairs.Select(p => p.X), o) : null,
            Limitations = ["Asociación exploratoria. Las sesiones pueden depender entre sí y diferir en recorrido o esfuerzo.",
                "Se contrasta el signo al retirar por separado la primera y la última observación."]
        });
    }

    private static void Groups(AnalysisData data, ActivityRow[] runs, Func<ActivityRow, bool> followsStrength)
    {
        var o = data.Options;
        var groups = runs.ToLookup(followsStrength);
        double[] Values(bool key) => groups[key].Where(r => r.Pace > 0).Select(r => r.Pace!.Value).ToArray();
        var a = Values(false);
        var b = Values(true);
        var baseline = a.Length >= o.Descriptive ? Describe(a, o) : null;
        var after = b.Length >= o.Descriptive ? Describe(b, o) : null;
        var delta = after?.Median - baseline?.Median;
        data.Insights.Add(new("relation.strength", "pattern", "Ritmo tras días con fuerza", "s/km",
            "Diferencia de medianas, con fuerza registrada menos sin fuerza registrada.",
            $"Fuerza en los {o.PriorStrengthDays} días anteriores. Se excluye el mismo día del criterio.",
            [new("carreras sin fuerza previa", groups[false].Count(), a.Length, o.PerGroup),
             new("carreras con fuerza previa", groups[true].Count(), b.Length, o.PerGroup)],
            new[] { false, true }.SelectMany(key => groups[key].Where(x => x.Pace > 0)
                .TakeLast(AnalyticsOptions.EvidenceLimit / 2)
                .Select(x => x.Reference(x.Pace) with { ComparedValue = key ? 1 : 0 })).ToArray())
        {
            TimeCoverage = [TimeCoverage.Of("sin fuerza previa", groups[false].Where(x => x.Pace > 0).Select(x => x.Date), o),
                TimeCoverage.Of("con fuerza previa", groups[true].Where(x => x.Pace > 0).Select(x => x.Date), o)],
            Value = after?.Median, Baseline = baseline?.Median, Difference = delta,
            Distribution = after, ReferenceDistribution = baseline, ChangePercent = Percent(delta, baseline?.Median),
            Result = delta.HasValue && StableContrast(a, b, delta.Value) ? Finding.Observed : Finding.Unclear,
            Limitations = ["Agrupación exploratoria sin controlar el tipo de carrera. Puede faltar registro de fuerza."]
        });
    }
}
