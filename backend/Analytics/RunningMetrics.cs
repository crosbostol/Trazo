using static Progress.Api.Analytics.Statistics;

namespace Progress.Api.Analytics;

internal sealed record Milestone(double Km, int Count, int WithWalking, int UnknownWalking, Evidence? Latest);
internal sealed record Endurance(int Runs, Evidence? Longest, Milestone[] Milestones, long? RunningSeconds,
    double? PercentOfTotal, double? PercentOfClassified, long? UnclassifiedSeconds, long? StoppedSeconds,
    int WithWalking, int WithoutWalking, int UnknownWalking, Evidence[] Latest);

internal static class RunningMetrics
{
    public static Endurance Calculate(AnalysisData data)
    {
        var runs = data.Runs;
        var o = data.Options;
        void Cover(string field, Func<ActivityRow, bool> valid) => data.Cover(field, runs, valid);
        Cover("distance", r => r.DistanceKm > 0);
        Cover("pace", r => r.Pace > 0);
        Cover("heartRate", r => r.HeartRate > 0);
        Cover("efficiency", r => r.Efficiency(o) > 0);
        Cover("cadence", r => r.Cadence > 0);
        Cover("stride", r => r.Stride > 0);
        Cover("power", r => r.Power > 0);
        Cover("recoveryHeartRate", r => r.RecoveryHeartRate > 0);
        Cover("runningTime", r => r.RunFraction.HasValue);
        Cover("walkingTime", r => r.WalkingSeconds.HasValue);
        Cover("movingTime", r => r.MovingSeconds >= 0 && r.MovingSeconds <= r.Total);
        Cover("classifiedTime", r => r.Classified);
        Cover("ascentPerKm", r => r.Climb.HasValue);
        Cover("runningRpe", r => r.Rpe.HasValue);
        var measured = runs.Where(r => r.DistanceKm > 0).ToArray();
        var longest = measured.MaxBy(r => r.DistanceKm);
        var goals = new[] { 10d, 15, 21.0975, 42.195 }.Select(km =>
        {
            var hits = measured.Where(x => x.DistanceKm >= km).ToArray();
            var last = hits.LastOrDefault();
            return new Milestone(km, hits.Length, hits.Count(x => x.WalkingSeconds > 0),
                hits.Count(x => x.WalkingSeconds == null), last?.Reference(last.DistanceKm));
        }).ToArray();
        data.Insights.Add(new("run.longest", "endurance", "Mayor distancia registrada", "km", "Máximo del período",
            "Carreras con distancia positiva, incluidas las que registran caminata.",
            [new("carreras", runs.Length, measured.Length, o.Individual)],
            longest == null ? [] : [longest.Reference(longest.DistanceKm)]) { Value = longest?.DistanceKm });
        data.Insights.Add(Trends.Weekly(data, "run.long", "endurance", "Evolución de las salidas largas", "km",
            $"Carreras de al menos {o.LongRunKm} km.", runs.Length,
            measured.Where(x => x.DistanceKm >= o.LongRunKm).Select(x => x.Reference(x.DistanceKm)).ToArray(), WeeklyStatistic.Maximum));
        data.Insights.Add(Trends.Compare(data, "run.distance", "endurance", "Distancia por carrera", "km",
            "Sesiones de carrera con distancia positiva.", runs, r => r.DistanceKm > 0 ? r.DistanceKm : null));
        data.Insights.Add(Trends.Weekly(data, "run.efficiency", "aerobic", "Eficiencia aproximada", "m/latido",
            $"60 000 / (ritmo medio × FC media). Tiempo total concordante con ritmo y distancia (±{o.IntervalTolerance:P0}).",
            runs.Length, runs.Where(x => x.Efficiency(o) > 0).Select(x => x.Reference(x.Efficiency(o))).ToArray())
            with { Limitations = ["Se asume que las medias de sesión cubren el mismo intervalo. No mide VO₂ máx."] });
        RunningPairs.Add(data);

        var timed = runs.Where(x => x.RunFraction.HasValue).ToArray();
        var classified = runs.Where(x => x.Classified).ToArray();
        var moving = runs.Where(x => x.MovingSeconds >= 0 && x.MovingSeconds <= x.Total).ToArray();
        long? seconds = timed.Length == 0 ? null : timed.Sum(x => (long)x.RunningSeconds!.Value);
        return new(runs.Length, longest?.Reference(longest.DistanceKm), goals, seconds,
            Percent(seconds, timed.Sum(x => (long)x.Total)),
            Percent(classified.Sum(x => (long)x.RunningSeconds!.Value),
                classified.Sum(x => (long)x.RunningSeconds!.Value + x.WalkingSeconds!.Value)),
            classified.Length == 0 ? null : classified.Sum(x => (long)x.Total - x.RunningSeconds!.Value - x.WalkingSeconds!.Value),
            moving.Length == 0 ? null : moving.Sum(x => (long)x.Total - x.MovingSeconds!.Value),
            runs.Count(x => x.WalkingSeconds > 0), runs.Count(x => x.WalkingSeconds == 0),
            runs.Count(x => x.WalkingSeconds == null),
            runs.TakeLast(AnalyticsOptions.EvidenceLimit).Select(x => x.Reference(x.DistanceKm)).ToArray());
    }
}
