using Progress.Api.Models;
using static Progress.Api.Analytics.AnalyticsOptions;

namespace Progress.Api.Analytics;

internal sealed record Effort(int Ms, int? Cm, int? Finish, int? After)
{
    public int? Drop => Finish - After;
}
internal sealed record Drift(int Seconds, double First, double Second);
internal sealed record Consistency(bool EqualTime, int[] Numbers, double SpreadPercent);

// Persist only reproducible, session-level measurements. No GPS or time series.
internal sealed record FitMetrics(int Version, int Samples, int TimerMs, int? LongestSeconds,
    Drift? Drift, Effort[] Efforts, Consistency? Regularity, FitZones? Zones)
{
    internal const int Current = 1;

    // Input has already passed FitSeries.Validate. Edges describe [t, t + 1).
    internal static FitMetrics Calculate(FitSeries s)
    {
        var n = s.ElapsedSeconds;
        var index = new int[n + 1];
        Array.Fill(index, -1);
        for (var i = 0; i < s.Seconds.Length; i++) index[s.Seconds[i]] = i;
        var running = new int[n + 1];
        var blocked = new int[n + 1];
        void Mark(int[] edges, int start, int end)
        {
            edges[start]++;
            edges[end]--;
        }
        foreach (var segment in s.Segments)
            Mark(segment.Kind == "run" ? running : blocked, segment.Start, segment.End);
        var pause = new int[n + 1];
        for (var i = 0; i < s.PauseEdges.Length; i += 2)
            Mark(pause, s.PauseEdges[i], s.PauseEdges[i + 1]);
        var laps = s.Laps.Where(l => l.Intensity == "interval" || l.Intensity == "active" && l.Step != null).ToArray();
        var effort = new int[n + 1];
        foreach (var l in laps) Mark(effort, l.Start, l.End);
        var longest = 0;
        var run = 0;
        var stable = 0;
        Drift? drift = null;
        var gaps = new int[n + 1];
        var missingPulse = new int[n + 2];
        for (var t = 0; t <= n; t++)
        {
            int i = index[t];
            missingPulse[t + 1] = missingPulse[t] + (i < 0 || s.Bpm[i] == null ? 1 : 0);
            if (t == n) break;
            if (t > 0)
            {
                running[t] += running[t - 1];
                blocked[t] += blocked[t - 1];
                pause[t] += pause[t - 1];
                effort[t] += effort[t - 1];
            }
            var valid = pause[t] == 0 && i >= 0 && index[t + 1] >= 0;
            gaps[t + 1] = gaps[t] + (valid ? 0 : 1);
            var moving = valid && running[t] > 0 && blocked[t] == 0 && s.SpeedMmS[i] != 0;
            run = moving ? run + 1 : 0;
            longest = Math.Max(longest, run);
            if (moving && effort[t] == 0 && s.Bpm[i] != null && s.SpeedMmS[i] > 0 && s.AltitudeDm[i] != null)
                stable++;
            else
            {
                Consider(t);
                stable = 0;
            }
        }
        Consider(n);

        void Consider(int end)
        {
            // Compare complete minutes in equal halves. Reject a variable stretch instead
            // of selecting a favorable pair of minutes inside it.
            var length = stable / (2 * DriftBlockSeconds) * (2 * DriftBlockSeconds);
            if (length < DriftMinimumSeconds || length <= (drift?.Seconds ?? 0)) return;
            var first = index[end - stable];
            double lowPace = double.MaxValue, highPace = 0, lowGrade = double.MaxValue, highGrade = double.MinValue;
            int a = 0, b = 0;
            for (var offset = 0; offset < length; offset += DriftBlockSeconds)
            {
                var start = first + offset;
                var stop = start + DriftBlockSeconds;
                double mm = 0;
                for (var i = start; i < stop; i++)
                {
                    mm += s.SpeedMmS[i]!.Value;
                    if (offset < length / 2) a += s.Bpm[i]!.Value;
                    else b += s.Bpm[i]!.Value;
                }
                var pace = 1e6 * DriftBlockSeconds / mm;
                var grade = (s.AltitudeDm[stop - 1]!.Value - s.AltitudeDm[start]!.Value) * 10000d /
                    (mm - s.SpeedMmS[stop - 1]!.Value);
                lowPace = Math.Min(lowPace, pace);
                highPace = Math.Max(highPace, pace);
                lowGrade = Math.Min(lowGrade, grade);
                highGrade = Math.Max(highGrade, grade);
                if (highPace - lowPace > DriftPaceTolerance || highGrade - lowGrade > DriftGradeTolerance) return;
            }
            drift = new(length, Math.Round(a * 2d / length, 2), Math.Round(b * 2d / length, 2));
        }

        var efforts = new Effort[laps.Length];
        for (var j = 0; j < laps.Length; j++)
        {
            var l = laps[j];
            var end = l.End;
            var after = end + RecoverySeconds;
            var measured = l.TimerMs > 0 && end > l.Start && gaps[end] == gaps[l.Start] &&
                Math.Abs(l.TimerMs - (end - l.Start) * 1000) <= EquivalentTimeMs;
            var recovered = measured && after <= n && (j + 1 == laps.Length || laps[j + 1].Start >= after)
                && gaps[after] == gaps[end] && missingPulse[after + 1] == missingPulse[end];
            efforts[j] = new(l.TimerMs, measured ? l.DistanceCm : null,
                measured ? s.Bpm[index[end]] : null, recovered ? s.Bpm[index[after]] : null);
        }
        var zones = s.HeartZones;
        if (zones != null && zones.TimeMs.Sum() + zones.BelowMs == 0) zones = null;
        return new(Current, s.Seconds.Length, s.TimerMs, longest > 0 ? longest : null,
            drift, efforts, Equivalent(efforts), zones);
    }

    // Largest comparable group, preferring equal time on ties. No chaining tolerances.
    private static Consistency? Equivalent(Effort[] efforts)
    {
        var valid = Enumerable.Range(0, efforts.Length).Where(i => efforts[i].Cm > 0).ToArray();
        Consistency? best = null;
        foreach (var time in new[] { true, false })
        {
            int Key(int i) => time ? efforts[i].Ms : efforts[i].Cm!.Value;
            var ordered = valid.OrderBy(Key).ToArray();
            int left = 0, from = 0, size = 0;
            for (int right = 0; right < ordered.Length; right++)
            {
                while (Key(ordered[right]) - Key(ordered[left]) >
                    (time ? EquivalentTimeMs : Key(ordered[left]) * EquivalentDistanceFraction)) left++;
                if (right - left + 1 > size) (from, size) = (left, right - left + 1);
            }
            if (size < MinimumEfforts || size <= (best?.Numbers.Length ?? 0)) continue;
            var group = ordered[from..(from + size)].Order().ToArray();
            var values = group.Select(i => (double)(time ? efforts[i].Cm!.Value : efforts[i].Ms)).ToArray();
            best = new(time, group.Select(i => i + 1).ToArray(),
                Math.Round(100 * (values.Max() - values.Min()) / Statistics.Median(values)!.Value, 2));
        }
        return best;
    }
}
