using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Progress.Api.Data;
using Progress.Api.Models;

namespace Progress.Api.Analytics;

internal sealed class SqlAnalyticsSource(ProgressDbContext db) : IAnalyticsSource
{
    internal static IQueryable<ActivityRow> ActivityQuery(IQueryable<Activity> source, DateRange range,
        ActivityRow? cursor)
    {
        var activities = source.Where(a => a.Date >= range.From && a.Date <= range.To);
        if (cursor != null)
            activities = activities.Where(a => a.Date > cursor.Date ||
                a.Date == cursor.Date && a.Id.CompareTo(cursor.Id) > 0);
        return activities.OrderBy(a => a.Date).ThenBy(a => a.Id)
            .Select(a => new ActivityRow
            {
                Id = a.Id, Date = a.Date, Type = a.Type, DurationSeconds = a.DurationSeconds,
                Energy = a.Energy, Mood = a.Mood, Rpe = a.Rpe,
                DistanceKm = a.Running != null ? a.Running.DistanceKm : a.Walking != null ? a.Walking.DistanceKm : null,
                TrainingLoad = a.Running != null ? a.Running.TrainingLoad : a.Walking != null ? a.Walking.TrainingLoad : null,
                Pace = a.Running == null ? null : a.Running.AveragePaceSecondsPerKm,
                HeartRate = a.Running == null ? null : a.Running.AverageHeartRate,
                Ascent = a.Running == null ? null : a.Running.TotalAscentMeters,
                TotalSeconds = a.Running == null ? null : a.Running.TotalDurationSeconds,
                MovingSeconds = a.Running == null ? null : a.Running.MovingDurationSeconds,
                RunningSeconds = a.Running == null ? null : a.Running.RunningDurationSeconds,
                WalkingSeconds = a.Running == null ? null : a.Running.WalkingDurationSeconds,
                Cadence = a.Running == null ? null : a.Running.AverageCadence,
                Stride = a.Running == null ? null : a.Running.AverageStrideLengthMeters,
                Power = a.Running == null ? null : a.Running.AveragePowerWatts,
                RecoveryHeartRate = a.Running == null ? null : a.Running.RecoveryHeartRate
            }).Take(AnalyticsOptions.PageSize);
    }

    internal static IQueryable<StrengthRow> StrengthQuery(IQueryable<Activity> source, DateRange range,
        StrengthRow? cursor)
    {
        var sets = from a in source
                   where a.Date >= range.From && a.Date <= range.To && a.Type == ActivityType.Strength
                   from e in a.Exercises
                   from s in e.Sets
                   select new { a, e, s };
        if (cursor != null)
            sets = sets.Where(x => x.a.Date > cursor.Date || x.a.Date == cursor.Date &&
                x.s.Id.CompareTo(cursor.SetId) > 0);
        return sets.OrderBy(x => x.a.Date).ThenBy(x => x.s.Id)
            .Select(x => new StrengthRow
            {
                ActivityId = x.a.Id, Date = x.a.Date, CreatedAt = x.a.CreatedAt, ExerciseId = x.e.Id,
                ExerciseOrder = x.e.Order, Name = x.e.ExerciseName, SetId = x.s.Id, SetNumber = x.s.SetNumber,
                Reps = x.s.Reps, WeightKg = x.s.WeightKg, DurationSeconds = x.s.DurationSeconds, Side = x.s.Side
            }).Take(AnalyticsOptions.PageSize);
    }

    public IAsyncEnumerable<AnalysisPage<ActivityRow>> Activities(DateRange range, CancellationToken ct) =>
        Pages<ActivityRow>(cursor => ActivityQuery(db.Activities.AsNoTracking(), range, cursor), ct);

    public IAsyncEnumerable<AnalysisPage<StrengthRow>> Strength(DateRange range, CancellationToken ct) =>
        Pages<StrengthRow>(cursor => StrengthQuery(db.Activities.AsNoTracking(), range, cursor), ct);

    private static async IAsyncEnumerable<AnalysisPage<T>> Pages<T>(Func<T?, IQueryable<T>> query,
        [EnumeratorCancellation] CancellationToken ct) where T : class
    {
        T? cursor = null;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var page = await query(cursor).ToListAsync(ct);
            yield return new(page);
            if (page.Count < AnalyticsOptions.PageSize) yield break;
            cursor = page[^1];
        }
    }
}
