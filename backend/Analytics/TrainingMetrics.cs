using Progress.Api.Models;
using static Progress.Api.Analytics.Statistics;

namespace Progress.Api.Analytics;

internal sealed record LoadBlock(DateRange Range, Volume Totals);
internal sealed record Gap(DateOnly Last, DateOnly Return, int DaysWithoutRecord, int PriorStreak,
    Volume PriorWeek, double? MedianRpe, string? Exclusion, Evidence Before, Evidence After, double? PaceChange)
{
    public bool Independent => Exclusion == null;
}
internal sealed record Continuity(int ActiveDays, int LongestStreak, int RecordedWeeks, int CalendarWeeks,
    int? DaysSinceLast, Gap[] Gaps);
internal sealed record TrainingSummary(LoadBlock[] LoadBlocks, Continuity All, Continuity Running);

internal static class TrainingMetrics
{
    public static TrainingSummary Calculate(AnalysisData data)
    {
        var o = data.Options;
        var sessions = data.Selected;
        var all = AnalyzeGaps(data, false);
        var running = AnalyzeGaps(data, true);
        var blocks = Blocks(data);
        var durations = sessions.Select(x => x.Minutes).ToArray();
        data.Insights.Add(new("volume.duration", "volume", "Duración de las sesiones", "min",
            "Mediana y dispersión", "Actividades del período seleccionado.",
            [new("sesiones", sessions.Length, durations.Length, o.Descriptive)],
            sessions.TakeLast(AnalyticsOptions.EvidenceLimit).Select(x => x.Reference(x.Minutes)).ToArray())
        {
            Value = durations.Length >= o.Descriptive ? Median(durations) : null,
            Distribution = durations.Length >= o.Descriptive ? Describe(durations, o) : null
        });
        CompareLoad(data, blocks, false);
        CompareLoad(data, blocks, true);
        return new(blocks, all, running);
    }

    private static LoadBlock[] Blocks(AnalysisData data)
    {
        var last = data.Period.Selected.To;
        var groups = data.History.ToLookup(x => (last.DayNumber - x.Date.DayNumber) / 7);
        var result = new List<LoadBlock>();
        for (var i = 0; i <= data.Options.LoadBlocks && last.DayNumber >= 7 * i; i++)
        {
            var end = last.AddDays(-7 * i);
            result.Add(new(new(DateOnly.FromDayNumber(Math.Max(0, end.DayNumber - 6)), end),
                Volume.Of(groups[i].ToArray())));
        }
        return result.ToArray();
    }

    private static void CompareLoad(AnalysisData data, LoadBlock[] blocks, bool garmin)
    {
        var o = data.Options;
        double? Read(Volume v) => garmin ? v.GarminLoad : v.PerceivedLoad;
        var recent = Read(blocks[0].Totals);
        var values = blocks.Skip(1).Select(b => Read(b.Totals)).OfType<double>().ToArray();
        var spread = values.Length >= o.Descriptive ? Describe(values, o) : null;
        var delta = recent - spread?.Median;
        var evidence = data.History.Where(x => blocks[0].Range.Contains(x.Date) &&
            (garmin ? x.TrainingLoad : x.Load) != null).TakeLast(AnalyticsOptions.EvidenceLimit)
            .Select(x => x.Reference(garmin ? x.TrainingLoad : x.Load)).ToArray();
        data.Insights.Add(new(garmin ? "load.garmin" : "load.rpe", "load",
            garmin ? "Carga Garmin registrada" : "Carga percibida registrada", garmin ? "Garmin" : "min × RPE",
            $"Suma de los últimos 7 días frente a la mediana de {o.LoadBlocks} bloques anteriores de 7 días.",
            garmin ? "Solo cargas Garmin de carrera y caminata." : "Minutos por RPE en cada sesión con esfuerzo registrado.",
            [new("bloque actual", 1, recent.HasValue ? 1 : 0, o.Individual),
             new("bloques anteriores", blocks.Length - 1, values.Length, o.LoadBlocks)], evidence)
        {
            Value = recent, Baseline = spread?.Median, Distribution = spread, Difference = delta,
            ChangePercent = Percent(delta, spread?.Median),
            Result = delta == 0 ? Finding.Unclear : Finding.Observed,
            Limitations = ["Las sumas dependen de la cobertura. Un bloque sin datos no equivale a carga cero.",
                "Los bloques terminan en la fecha de corte y pueden incluir días previos al filtro."]
        });
    }

    private static Continuity AnalyzeGaps(AnalysisData data, bool running)
    {
        var o = data.Options;
        var range = data.Period.Selected;
        var days = data.History.Where(x => !running || x.Type == ActivityType.Running)
            .GroupBy(x => x.Date).Select(g => (Date: g.Key, Rows: g.ToArray())).ToArray();
        var gaps = new List<Gap>();
        var streak = 0;
        var longest = 0;
        var active = 0;
        var lastEpisodeEnd = -1;
        for (var i = 0; i < days.Length; i++)
        {
            var current = days[i];
            if (current.Date < range.From) continue;
            active++;
            var prior = i == 0 ? default : days[i - 1];
            var distance = i == 0 ? 0 : current.Date.DayNumber - prior.Date.DayNumber;
            if (distance > 1 && prior.Date >= range.From)
            {
                var first = prior.Date.DayNumber - 6;
                var previous = days.Skip(Math.Max(0, i - 7)).Take(Math.Min(i, 7))
                    .Where(d => d.Date.DayNumber >= first).SelectMany(d => d.Rows).ToArray();
                var end = current.Date.DayNumber + o.FollowUpDays - 1;
                var exclusion = distance - 1 < o.GapDays ? "Hueco breve." :
                    days[0].Date.DayNumber > first ? "Falta historial previo." :
                    end > range.To.DayNumber ? "Seguimiento incompleto." :
                    first <= lastEpisodeEnd ? "Se solapa con otro episodio." : null;
                if (exclusion == null) lastEpisodeEnd = end;
                // No chronological inference from upload time for same-day sessions.
                var a = prior.Rows![0];
                var b = current.Rows[0];
                var compare = prior.Rows.Length == 1 && current.Rows.Length == 1 &&
                    a.Type == ActivityType.Running && b.Type == ActivityType.Running &&
                    a.Pace > 0 && b.Pace > 0 && a.HeartRate > 0 && b.HeartRate > 0 &&
                    Math.Abs(a.HeartRate.Value - b.HeartRate.Value) <= o.HeartTolerance &&
                    Comparability.Similar(a, b, o);
                gaps.Add(new(prior.Date, current.Date, distance - 1, streak, Volume.Of(previous),
                    Median(previous.Where(x => x.Rpe.HasValue).Select(x => (double)x.Rpe!.Value)), exclusion,
                    a.Reference(a.Pace), b.Reference(b.Pace), compare ? b.Pace - a.Pace : null));
            }
            streak = distance == 1 ? streak + 1 : 1;
            longest = Math.Max(longest, streak);
        }
        var episodes = gaps.Where(x => x.Independent).ToArray();
        if (running) AnalyzeReturns(data, episodes);
        var loads = episodes.Select(x => x.PriorWeek.PerceivedLoad).OfType<double>().ToArray();
        var spread = loads.Length >= o.Episodes ? Describe(loads, o) : null;
        data.Insights.Add(new(running ? "gap.running" : "gap.all", "gap",
            running ? "Carga de carrera antes de una pausa en los registros" : "Carga previa a períodos sin registro",
            "min × RPE", "Mediana de la carga registrada los 7 días previos, incluido el último día activo.",
            $"Huecos de al menos {o.GapDays} días entre registros, con semana previa observable y {o.FollowUpDays} días de seguimiento desde la vuelta. Ventanas sin solapamiento.",
            [new("episodios independientes", gaps.Count, episodes.Length, o.Episodes),
             new("episodios con carga", episodes.Length, loads.Length, o.Episodes)],
            episodes.Where(x => x.PriorWeek.PerceivedLoad.HasValue).TakeLast(AnalyticsOptions.EvidenceLimit)
                .Select(x => x.Before with { Value = x.PriorWeek.PerceivedLoad, ComparedWith = x.After.Id, ComparedDate = x.Return }).ToArray())
        {
            Value = spread?.Median, Distribution = spread,
            Limitations = ["Los días sin registro no acreditan descanso. La carga previa no explica por sí sola una interrupción."]
        });
        return new(active, longest, days.Where(d => d.Date >= range.From)
            .Select(d => AnalysisPeriod.Monday(d.Date)).Distinct().Count(), data.Weeks.Length,
            active == 0 ? null : range.To.DayNumber - days[^1].Date.DayNumber, gaps.ToArray());
    }

    private static void AnalyzeReturns(AnalysisData data, Gap[] episodes)
    {
        var o = data.Options;
        var comparable = episodes.Where(x => x.PaceChange != null).ToArray();
        var deltas = comparable.Select(x => x.PaceChange!.Value).ToArray();
        var spread = comparable.Length >= o.Descriptive ? Describe(deltas, o) : null;
        var direction = comparable.Length >= o.Pairs ? Differences(deltas) : null;
        var baseline = spread == null ? null : Median(comparable.Select(x => x.Before.Value!.Value));
        data.Insights.Add(new("gap.return", "gap", "Ritmo al volver a correr", "s/km",
            "Mediana de diferencias entre la primera carrera de vuelta y la última previa a cada hueco.",
            $"Episodios independientes con una sola carrera en cada fecha y FC media ±{o.HeartTolerance} ppm. " +
                Comparability.Criteria(o),
            [new("pares de regreso", episodes.Length, comparable.Length, o.Pairs)],
            comparable.TakeLast(AnalyticsOptions.EvidenceLimit).Select(x => x.After with
                { ComparedWith = x.Before.Id, ComparedDate = x.Last, ComparedValue = x.Before.Value }).ToArray())
        {
            Value = spread == null ? null : Median(comparable.Select(x => x.After.Value!.Value)),
            Baseline = baseline, Difference = spread?.Median, ChangePercent = Percent(spread?.Median, baseline),
            Distribution = spread, Sensitivity = direction, Result = Trends.Clear(direction, o) ? Finding.Observed : Finding.Unclear,
            Limitations = ["Las condiciones de cada regreso pueden diferir. El hueco no explica por sí solo el cambio de ritmo."]
        });
    }
}
