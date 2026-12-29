import type { RunFit } from "./decode";

export type Series = RunFit["series"];
export type Lap = Series["laps"][number];
export type Value = number | null;
export type WindowRange = { start: number; end: number };

export function clock(seconds: number) {
  const n = Math.round(seconds),
    h = Math.floor(n / 3600);
  return (
    (h ? h + ":" : "") +
    String(Math.floor(n / 60) % 60).padStart(h ? 2 : 1, "0") +
    ":" +
    String(n % 60).padStart(2, "0")
  );
}
export function km(cm: number, precision = 2) {
  return (cm / 100000).toFixed(precision).replace(".", ",");
}
export function pace(speed: Value) {
  return speed != null && speed > 0 ? 1e6 / speed : null;
}
export function zoom(t: number, total: number): WindowRange {
  const start = Math.max(0, Math.min(total - 120, t - 60));
  return { start, end: Math.min(start + 120, total) };
}
export function nearest(values: number[], value: number) {
  let a = 0,
    b = values.length - 1;
  while (a < b) {
    const middle = (a + b) >>> 1;
    if (values[middle] < value) a = middle + 1;
    else b = middle;
  }
  return a > 0 && value - values[a - 1] < values[a] - value ? a - 1 : a;
}

// Keep the original sample index throughout. Equal distances (stops) remain
// individually reachable via the slider, even when they share an x coordinate.
export function scaleFor(s: Series, range: WindowRange, byDistance: boolean) {
  const indices: number[] = [],
    distances: number[] = [];
  let previous = 0,
    canDistance = true;
  s.seconds.forEach((t, i) => {
    if (t < range.start || t > range.end) return;
    indices.push(i);
    const d = s.distanceCm[i];
    if (d == null || d < previous) canDistance = false;
    else {
      distances.push(d);
      previous = d;
    }
  });
  canDistance =
    canDistance && distances.length > 1 && distances.at(-1)! > distances[0];
  const distance = canDistance && byDistance;
  const x = distance ? distances : indices.map((i) => s.seconds[i]);
  const low = distance ? x[0] : range.start,
    high = distance ? x.at(-1)! : range.end;
  const ratio = (v: number) => (v - low) / Math.max(1, high - low);
  const fractions = x.map(ratio);
  const pause = new Set<number>();
  const breaks = new Set<number>();
  let edge = 0;
  for (let j = 0; j < indices.length; j++) {
    const i = indices[j],
      t = s.seconds[i],
      prev = s.seconds[i - 1];
    while (edge < s.pauseEdges.length && s.pauseEdges[edge + 1] <= t) edge += 2;
    if (edge < s.pauseEdges.length && t > s.pauseEdges[edge]) pause.add(j);
    if (
      j === 0 ||
      t - prev > 1 ||
      pause.has(j - 1) ||
      s.pauseEdges[edge - 1] === t
    )
      breaks.add(j);
  }
  function atTime(t: number) {
    if (t <= range.start) return 0;
    if (t >= range.end) return 1;
    return distance
      ? fractions[nearest(indices, nearest(s.seconds, t))]
      : ratio(t);
  }
  return {
    indices,
    x,
    low,
    high,
    canDistance,
    distance,
    fractions,
    breaks,
    pause,
    atTime,
    labels: [0, 0.25, 0.5, 0.75, 1].map((q) =>
      distance ? km(low + (high - low) * q) : clock(low + (high - low) * q),
    ),
  };
}
export type Scale = ReturnType<typeof scaleFor>;

// First, minimum, maximum and last in chronological order per bucket. Never
// aggregate across missing values or a pause. Cursor readings use full data.
export function trace(
  values: Value[],
  scale: Scale,
  mode: "line" | "pace" | "step" = "line",
) {
  const coordinates: Value[] = [],
    raw: Value[] = [];
  let min = Infinity,
    max = -Infinity,
    clipped = false;
  scale.indices.forEach((i, j) => {
    const v = scale.pause.has(j) ? null : values[i];
    raw.push(v);
    if (v == null) return;
    const y = mode === "pace" ? Math.min(v, 1800) : v;
    if (v !== y) clipped = true;
    min = Math.min(min, y);
    max = Math.max(max, y);
  });
  const hasData = min !== Infinity;
  const runs: string[] = [],
    areas: string[] = [];
  let first = -1,
    last = -1,
    lower = -1,
    upper = -1,
    bucket = -1;
  let start = "",
    end = "",
    path = "";
  function flush() {
    if (first < 0) return;
    for (const i of [
      ...new Set([first, Math.min(lower, upper), Math.max(lower, upper), last]),
    ]) {
      const x = (scale.fractions[i] * 1000).toFixed(2),
        y = coordinates[i]!.toFixed(2);
      if (!path) {
        start = x;
        path = "M" + x + " " + y + "h0.01";
      } else path += mode === "step" ? "H" + x + "V" + y : "L" + x + " " + y;
      end = x;
    }
    first = -1;
  }
  function close() {
    flush();
    if (path) {
      runs.push(path);
      areas.push(path + "L" + end + " 100L" + start + " 100Z");
      path = "";
    }
  }
  raw.forEach((v, i) => {
    if (v == null || scale.breaks.has(i)) close();
    if (v == null) {
      coordinates.push(null);
      return;
    }
    const y = mode === "pace" ? Math.min(1800, v) : v;
    const relative = min === max ? 0.5 : (y - min) / (max - min);
    coordinates.push(7 + 86 * (mode === "pace" ? relative : 1 - relative));
    const k = Math.floor(scale.fractions[i] * 640);
    if (k !== bucket) flush();
    if (first < 0) {
      first = lower = upper = i;
      bucket = k;
    }
    if (raw[lower]! > v) lower = i;
    if (raw[upper]! < v) upper = i;
    last = i;
  });
  close();
  return {
    min,
    max,
    clipped,
    hasData,
    coordinates,
    line: runs.join(""),
    area: areas.join(""),
  };
}
