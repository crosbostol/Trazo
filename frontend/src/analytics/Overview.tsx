import FitEvolution from "./FitEvolution";
import Journal from "./Journal";
import { useState, useEffect, useRef } from "react";
import {
  Activity,
  CalendarCheck,
  Timer,
  Route,
  ChevronLeft,
  ChevronRight,
} from "lucide-react";
import { dateLabel, decimal, typeLabel } from "../format";
import { metrics, amount, span, timeLabel, splitInsights } from "./display";
import type { Report, Week } from "./types";
import Finding from "./Finding";

function WeekChart({ weeks }: { weeks: Week[] }) {
  const [key, setKey] = useState<keyof typeof metrics>("Tiempo");
  const [cursor, setCursor] = useState(
    weeks.findLastIndex((w) => w.totals.sessions > 0),
  );
  const wrap = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const el = wrap.current;
    const bar = el?.children[cursor] as HTMLElement | undefined;
    if (el && bar)
      el.scrollLeft = bar.offsetLeft + bar.clientWidth / 2 - el.clientWidth / 2;
  }, [cursor]);
  const { read, unit } = metrics[key];
  const peak = Math.max(1, ...weeks.map((w) => read(w) ?? 0));
  const current = weeks[cursor];
  const value = (week: Week) =>
    !week.totals.sessions
      ? "Sin registros"
      : read(week) == null
        ? "Sin dato"
        : key === "Tiempo"
          ? timeLabel(read(week))
          : amount(read(week), unit);
  return (
    <section className="ev-chart">
      <div className="ev-row">
        <h2>Semana a semana</h2>
        <select
          aria-label="Métrica semanal"
          value={key}
          onChange={(e) => setKey(e.target.value as keyof typeof metrics)}
        >
          {Object.keys(metrics).map((m) => (
            <option key={m}>{m}</option>
          ))}
        </select>
      </div>
      <p className="ev-muted">
        {
          {
            Tiempo: "Tiempo registrado en todos los deportes",
            Carga: "Minutos × esfuerzo percibido (RPE)",
            Distancia: "Kilómetros de carrera y caminata",
            Ritmo: "Mediana en carrera · menos es más rápido",
            FC: "Frecuencia cardíaca media de cada carrera · mediana semanal",
          }[key]
        }
      </p>
      <div
        className="ev-plot"
        ref={wrap}
        role="group"
        aria-label="Selecciona una semana"
      >
        {weeks.map((w, i) => (
          <button
            key={w.range.from}
            aria-label={span(w.range) + " · " + value(w)}
            aria-pressed={cursor === i}
            onClick={() => setCursor(i)}
          >
            <span className="ev-track" data-missing={read(w) == null}>
              <span
                className="ev-bar"
                style={{ height: ((read(w) ?? 0) / peak) * 100 + "%" }}
              />
            </span>
            <span>
              {dateLabel(w.range.from).split(" ")[0]}
              <br />
              {dateLabel(w.range.from).split(" ").at(-1)?.slice(0, 3)}
            </span>
          </button>
        ))}
      </div>
      <div className="ev-week">
        <button
          aria-label="Semana anterior"
          disabled={!cursor}
          onClick={() => setCursor(cursor - 1)}
        >
          <ChevronLeft />
        </button>
        <div aria-live="polite">
          <b>{value(current)}</b>
          <p>
            {span(current.range)} · {current.totals.sessions}{" "}
            {current.totals.sessions === 1 ? "sesión" : "sesiones"}
            {current.range.days < 7 && " · Parcial"}
            {key === "Carga" && " · " + current.totals.withRpe + " con RPE"}
          </p>
        </div>
        <button
          aria-label="Semana siguiente"
          disabled={cursor === weeks.length - 1}
          onClick={() => setCursor(cursor + 1)}
        >
          <ChevronRight />
        </button>
      </div>
    </section>
  );
}

export default function Overview({ report: r }: { report: Report }) {
  const { featured, groups } = splitInsights(r);
  const {
    totals: t,
    training: { all },
  } = r;
  return (
    <>
      <div className="ev-highlights" aria-label="Lo más relevante">
        {featured.slice(0, 2).map((i) => (
          <Finding key={i.code} item={i} period={r.period} />
        ))}
      </div>
      <section className="panel ev-summary">
        <div className="ev-numbers">
          {[
            { icon: Activity, label: "Sesiones", value: t.sessions },
            { icon: Timer, label: "Tiempo", value: timeLabel(t.minutes) },
            { icon: Route, label: "Distancia", value: amount(t.km, "km") },
            {
              icon: CalendarCheck,
              label: "Semanas activas",
              value: all.recordedWeeks + " / " + all.calendarWeeks,
            },
          ].map(({ icon: Icon, label, value }) => (
            <div key={label}>
              <span>
                <Icon size={16} />
                {label}
              </span>
              <strong>{value}</strong>
            </div>
          ))}
        </div>
        <WeekChart weeks={r.weeks} />
        <aside className="ev-sports">
          <h2>Tu constancia</h2>
          <p>
            <strong>{t.activeDays}</strong>{" "}
            {t.activeDays === 1 ? "día activo" : "días activos"} · Racha máxima
            de {all.longestStreak} {all.longestStreak === 1 ? "día" : "días"}
          </p>
          {r.sports.map(({ type, totals }) => (
            <div key={type}>
              <div className="ev-row">
                <b>
                  {typeLabel[type]} · {totals.sessions}
                </b>
                <span>{timeLabel(totals.minutes)}</span>
              </div>
              <div className="ev-line">
                <i
                  style={{ width: (100 * totals.minutes) / t.minutes + "%" }}
                />
              </div>
              {totals.km != null && <small>{decimal(totals.km, 2)} km</small>}
            </div>
          ))}
          <p className="ev-muted">
            El tiempo incluye todos los deportes. Un día sin registro no
            confirma descanso.
          </p>
        </aside>
      </section>

      <div className="ev-highlights">
        {featured.slice(2).map((i) => (
          <Finding key={i.code} item={i} period={r.period} />
        ))}
      </div>
      {r.fit && <FitEvolution fit={r.fit} insights={r.insights} />}
      <h2 className="ev-title">Explora tus datos</h2>
      <Journal report={r} />
      <h2 className="ev-title">Más análisis</h2>
      <section className="panel ev-groups">
        {groups.map((g) => (
          <details key={g.title}>
            <summary>
              {g.title}
              <small>{g.items.length} análisis</small>
            </summary>
            {g.items.map((i) => (
              <Finding key={i.code} item={i} period={r.period} />
            ))}
          </details>
        ))}
      </section>
      {r.limitations.map((x) => (
        <p className="ev-muted" key={x}>
          {x}
        </p>
      ))}
    </>
  );
}
