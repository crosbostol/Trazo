namespace Progress.Api.Analytics;

internal static class Comparability
{
    public static bool Similar(ActivityRow a, ActivityRow b, AnalyticsOptions o)
    {
        static bool Close(double x, double y, double tolerance) =>
            x > 0 && y > 0 && Math.Abs(x - y) <= tolerance * Math.Min(x, y);
        static bool Within(double? x, double? y, double tolerance) =>
            x == null || y == null || Math.Abs(x.Value - y.Value) <= tolerance;

        return a.DistanceKm is > 0 && b.DistanceKm is > 0 &&
            (a.DistanceKm >= o.LongRunKm) == (b.DistanceKm >= o.LongRunKm) &&
            Close(a.DistanceKm.Value, b.DistanceKm.Value, o.DistanceTolerance) &&
            Close(a.DurationSeconds, b.DurationSeconds, o.DurationTolerance) &&
            Within(a.Climb, b.Climb, o.ClimbTolerance) && Within(a.RunFraction, b.RunFraction, o.RunFractionTolerance) &&
            Within(a.Rpe, b.Rpe, o.RpeTolerance);
    }

    public static string Criteria(AnalyticsOptions o) =>
        FormattableString.Invariant($"Distancia ±{o.DistanceTolerance:P0} y duración ±{o.DurationTolerance:P0} sobre la menor, mismo grupo de distancia (corte {o.LongRunKm} km). Si constan ambos datos, ascenso ±{o.ClimbTolerance} m/km, fracción corriendo ±{o.RunFractionTolerance:P0} y RPE ±{o.RpeTolerance}.");
}
