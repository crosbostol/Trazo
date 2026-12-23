import { rangeError } from "../dashboardPeriod.ts";
import { dateLabel, decimal, duration } from "../format.ts";
import type { Report, Insight, Range, Week } from "./types";
export type Selection = { from: string; to: string; strength: boolean };
export function weeksEnding(to: string, weeks: 12 | 24) {
  const start = new Date(to + "T12:00:00Z");
  start.setUTCDate(start.getUTCDate() - weeks * 7 + 1);
  return { from: start.toISOString().slice(0, 10), to };
}
export function validate({ from, to }: Selection, today: string) {
  return (
    rangeError(from, to, today) ||
    (Date.parse(to) - Date.parse(from) >= 364 * 86400000
      ? "Selecciona hasta 52 semanas (364 días)."
      : "")
  );
}
export function query(s: Selection) {
  const params = new URLSearchParams({ from: s.from, to: s.to });
  if (s.strength) params.set("includeStrength", "true");
  return params.toString();
}
export function span({ from, to }: Pick<Range, "from" | "to">) {
  const year = (date: string) => date.slice(0, 4);
  if (from === to) return dateLabel(from, true);
  return (
    dateLabel(from) +
    (year(from) !== year(to) ? " " + year(from) : "") +
    " – " +
    dateLabel(to) +
    " " +
    year(to)
  );
}
function digits(unit: string) {
  if (unit === "km") return 4;
  return ["%", "min × RPE", "Garmin", "min"].includes(unit) ? 1 : 3;
}
export function signed(value: number | null, unit: string) {
  if (value == null) return "—";
  return (value > 0 ? "+" : "") + decimal(value, digits(unit)) + " " + unit;
}
export function amount(value: number | null, unit: string) {
  if (value == null) return "—";
  if (unit === "s/km") return duration(value) + " min/km";
  return decimal(value, digits(unit)) + " " + unit;
}
export function timeLabel(minutes: number | null) {
  if (minutes == null) return "—";
  const total = Math.round(minutes);
  if (total < 60) return total === 0 && minutes > 0 ? "<1 min" : total + " min";
  return (
    Math.floor(total / 60) +
    " h" +
    (total % 60 ? " " + (total % 60) + " min" : "")
  );
}
export const states = {
  Favorable: "Evolución favorable",
  Review: "Cambio a revisar",
  Unclear: "Sin cambio claro",
  Observed: "Observado",
  Insufficient: "En observación",
};
export function headline(i: Insight) {
  if (
    i.topic === "load" &&
    i.changePercent != null &&
    i.status !== "Insufficient"
  )
    return signed(i.changePercent, "%");
  if (i.difference != null) return signed(i.difference, i.unit);
  if (i.value != null) return amount(i.value, i.unit);
  const s = i.samples.find((x) => x.missing > 0);
  return s ? s.valid + " / " + s.minimum + " " + s.unit : "Sin estimación";
}
export const metrics = {
  Tiempo: { read: (w: Week) => w.totals.minutes, unit: "min" },
  Carga: { read: (w: Week) => w.totals.perceivedLoad, unit: "min × RPE" },
  Distancia: { read: (w: Week) => w.totals.km, unit: "km" },
  Ritmo: { read: (w: Week) => w.medianPace, unit: "s/km" },
  FC: { read: (w: Week) => w.medianHeartRate, unit: "ppm" },
};
export const topics: Record<string, string> = {
  load: "Carga",
  gap: "Pausas y regreso",
  aerobic: "Evolución aeróbica",
  endurance: "Resistencia",
  strength: "Fuerza",
  technique: "Técnica",
  pattern: "Relaciones",
  volume: "Volumen",
};
export function splitInsights({
  highlights,
  insights,
}: Pick<Report, "highlights" | "insights">) {
  const featured = highlights.flatMap((code) =>
    insights.filter((x) => x.code === code),
  );
  const rest = insights.filter((i) => !highlights.includes(i.code));
  return {
    featured,
    groups: Object.entries(topics)
      .map(([topic, title]) => ({
        title,
        items: rest.filter((i) => i.topic === topic),
      }))
      .filter((g) => g.items.length),
  };
}
