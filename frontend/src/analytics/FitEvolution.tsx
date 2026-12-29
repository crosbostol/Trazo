import { useState } from "react";
import { Link } from "react-router-dom";
import {
  Activity,
  ArrowUpRight,
  Footprints,
  HeartPulse,
  Timer,
  Waves,
  ChartNoAxesColumn,
  Watch,
} from "lucide-react";
import { dateLabel, decimal, duration } from "../format";
import type { FitReport, Insight, Evidence } from "./types";
import { signed } from "./display";
import "./fit-evolution.css";

function Source({ item }: { item: Evidence | null }) {
  return (
    item && (
      <Link to={"/activities/" + item.id}>
        {dateLabel(item.date)} <ArrowUpRight size={14} />
      </Link>
    )
  );
}

function Support({ insight }: { insight: Insight }) {
  return (
    <div className="fe-support">
      {insight.status !== "Insufficient" && (
        <p>
          {insight.interpretation}{" "}
          {insight.value != null && insight.code.startsWith("fit.") && (
            <b>{signed(insight.value, insight.unit)}</b>
          )}
        </p>
      )}
      {insight.status === "Insufficient" && <b>Para comparar</b>}
      <div>
        {insight.samples.map((s) => (
          <span key={s.unit}>
            {s.valid > s.minimum
              ? s.valid + " " + s.unit + " · mínimo " + s.minimum
              : s.valid + " de " + s.minimum + " " + s.unit}
            {s.missing > 0 &&
              (s.missing === 1 ? " · falta 1" : " · faltan " + s.missing)}
          </span>
        ))}
      </div>
      {insight.timeCoverage
        .filter((t) => t.missingDays > 0)
        .map((t) => (
          <small key={t.group}>
            Período {t.group} · {t.days} de {t.minimumDays} días con pares.
            {t.missingDays === 1
              ? "Falta 1 día."
              : "Faltan " + t.missingDays + " días."}
          </small>
        ))}
      {insight.code.startsWith("fit.") && insight.evidence.length > 1 && (
        <details>
          <summary>Ver carreras de referencia</summary>
          {insight.evidence
            .slice()
            .reverse()
            .map((e) => (
              <div key={e.id} className="fe-line">
                <Source item={e} />
                <strong>
                  {insight.code === "fit.continuous"
                    ? duration(e.value)
                    : decimal(e.value) +
                      (insight.code === "fit.regularity" ? " %" : " ppm")}
                </strong>
              </div>
            ))}
        </details>
      )}
      <details>
        <summary>Cómo se calcula</summary>
        <p>
          {insight.method} {insight.criteria}
        </p>
        {insight.limitations.map((l) => (
          <p key={l}>{l}</p>
        ))}
      </details>
    </div>
  );
}

function Intervals({
  session,
  recovery,
  seconds,
}: {
  session: NonNullable<FitReport["intervals"]>;
  recovery: boolean;
  seconds: number;
}) {
  const { efforts, regularity: g } = session;
  const included = new Set(g?.numbers);
  const values = efforts.map((e) =>
    recovery
      ? e.drop
      : g?.equalTime === false
        ? e.ms / 1000
        : e.cm == null
          ? null
          : e.cm / 100,
  );
  const max = Math.max(1, ...values.map((v) => Math.abs(v ?? 0)));
  const valid = recovery
    ? values.filter((v) => v != null).length
    : included.size;
  return (
    <>
      <div className="fe-line">
        <strong>
          Última serie · {valid} de {efforts.length} piques
        </strong>
        <Source item={session.run} />
      </div>
      <p>
        {recovery
          ? "Pulso al terminar y " +
            seconds +
            " s después. Un valor positivo indica que el pulso bajó. Uno negativo indica que subió. Se requiere pulso continuo sin pausa ni otro pique."
          : g
            ? (g.equalTime
                ? "Distancias en esfuerzos de duración similar."
                : "Tiempos en esfuerzos de distancia similar.") +
              " Menor dispersión significa piques más parejos."
            : "Se necesitan al menos dos piques medidos de tiempo o distancia similar."}
      </p>
      <div className="fe-bars">
        {efforts.map((e, i) => {
          const value = values[i],
            active = recovery ? value != null : included.has(i + 1);
          return (
            <div key={i} className={active ? "" : "fe-off"}>
              <b>#{i + 1}</b>
              <span>
                {recovery
                  ? decimal(e.finish) + " → " + decimal(e.after)
                  : g?.equalTime === false
                    ? e.cm == null
                      ? "—"
                      : decimal(e.cm / 100) + " m"
                    : duration(e.ms / 1000)}
              </span>
              <div>
                <i
                  style={{
                    width: active ? (Math.abs(value!) * 100) / max + "%" : "0%",
                  }}
                />
              </div>
              <strong>
                {value == null
                  ? "—"
                  : recovery
                    ? decimal(value) + " ppm"
                    : g?.equalTime === false
                      ? decimal(value) + " s"
                      : decimal(value) + " m"}
              </strong>
            </div>
          );
        })}
      </div>
      {valid < efforts.length && (
        <small>Se omiten las filas atenuadas del cálculo.</small>
      )}
    </>
  );
}

function Zones({
  zones: z,
  sessions,
}: {
  zones: NonNullable<FitReport["zones"]>;
  sessions: number;
}) {
  const total = z.timeMs.reduce((a, b) => a + b, z.belowMs);
  const row = (label: string, bounds: string, ms: number) => {
    const percent = (100 * ms) / z.timerMs;
    return (
      <div key={label}>
        <b>{label}</b>
        <span>{bounds}</span>
        <div>
          <i style={{ width: Math.min(100, percent) + "%" }} />
        </div>
        <strong>
          {duration(ms / 1000)} · {decimal(percent)}%
        </strong>
      </div>
    );
  };
  return (
    <>
      <p>
        Tiempo sobre el cronómetro de {z.compatible} de {sessions} carreras FIT.
        Se usan los límites de pulso más recientes, en ppm.
      </p>
      <div className="fe-bars fe-zones">
        {z.bounds.map((lo, i) =>
          row(
            "Z" + (i + 1),
            i + 1 < z.bounds.length
              ? lo + "–" + (z.bounds[i + 1] - 1)
              : "≥ " + lo,
            z.timeMs[i],
          ),
        )}
        {z.belowMs > 0 && row("↓", "< " + z.bounds[0], z.belowMs)}
        {total < z.timerMs && row("—", "Sin zona", z.timerMs - total)}
      </div>
      {z.changed > 0 && (
        <p>
          Los límites cambiaron. Carreras excluidas por usar otras zonas ·{" "}
          {z.changed}.
        </p>
      )}
    </>
  );
}

export default function FitEvolution({
  fit: f,
  insights,
}: {
  fit: FitReport;
  insights: Insight[];
}) {
  const z = f.zones;
  const top = z ? Math.max(...z.timeMs) : 0;
  const latest = (k: "drift" | "continuous" | "recovery" | "regularity") =>
    f[k].latest?.value ?? null;
  const tabs = [
    {
      id: "efficiency",
      label: "Eficiencia",
      icon: Activity,
      value: f.efficiency ? decimal(f.efficiency.value, 2) + " m/latido" : null,
    },
    {
      id: "continuous",
      label: "Carrera continua",
      icon: Footprints,
      value: f.continuous.best
        ? duration(f.continuous.best.value) + " min"
        : null,
    },
    {
      id: "drift",
      label: "Deriva cardíaca",
      icon: Waves,
      value: latest("drift") != null ? signed(latest("drift"), "ppm") : null,
    },
    {
      id: "recovery",
      label: "Recuperación",
      icon: HeartPulse,
      value:
        latest("recovery") != null
          ? decimal(latest("recovery")) + " ppm"
          : null,
    },
    {
      id: "regularity",
      label: "Regularidad",
      icon: Timer,
      value:
        latest("regularity") != null
          ? decimal(latest("regularity")) + " %"
          : null,
    },
    {
      id: "zones",
      label: "Zonas cardíacas",
      icon: ChartNoAxesColumn,
      value:
        z && top > 0
          ? "Z" +
            (z.timeMs.indexOf(top) + 1) +
            " · " +
            decimal((top * 100) / z.timerMs, 0) +
            "%"
          : z
            ? "Bajo Z1"
            : null,
    },
  ] as const;
  type Key = (typeof tabs)[number]["id"];
  const [key, setKey] = useState<Key>(
    f.intervals ? "recovery" : f.continuous.best ? "continuous" : "efficiency",
  );
  const metric = key === "efficiency" || key === "zones" ? null : f[key];
  const pairs = insights.find((i) => i.code === "run.heartRate");
  const title = tabs.find((t) => t.id === key)!.label;
  return (
    <section className="panel fe" aria-label="Análisis de carrera FIT">
      <div className="fe-line">
        <h2>Análisis de carrera</h2>
        <span>
          <Watch size={16} />
          {f.sessions} FIT
        </span>
      </div>
      {f.pending > 0 && (
        <p>
          FIT anteriores sin indicadores actualizados · {f.pending}. Sus datos
          generales siguen en el historial.
        </p>
      )}
      <div className="fe-choices">
        {tabs.map(({ id, label, icon: Icon, value }) => (
          <button key={id} aria-pressed={key === id} onClick={() => setKey(id)}>
            <span>
              <Icon size={17} />
              {label}
            </span>
            <strong>{value ?? "Sin datos"}</strong>
          </button>
        ))}
      </div>
      <div className="fe-body" aria-live="polite" key={key}>
        <h3>{title}</h3>
        {key === "efficiency" && (
          <>
            {f.efficiency ? (
              <div className="fe-line">
                <strong>Última carrera con ritmo y pulso válidos</strong>
                <Source item={f.efficiency} />
              </div>
            ) : (
              <p>
                Falta una carrera con pulso, ritmo, distancia y duración
                coherentes.
              </p>
            )}
            <p>
              Metros recorridos por latido en la sesión. Para ver si necesitas
              menos pulsaciones al mismo ritmo se comparan pares de carreras
              similares, incluidas las de JSON.
            </p>
            {pairs && (
              <>
                {pairs.status !== "Insufficient" &&
                  pairs.difference != null && (
                    <strong>
                      {signed(pairs.difference, "ppm")} a ritmo similar
                    </strong>
                  )}
                <Support insight={pairs} />
              </>
            )}
          </>
        )}
        {key === "continuous" && (
          <>
            {f.continuous.best ? (
              <div className="fe-line">
                <strong>
                  Mayor tramo · {duration(f.continuous.best.value)} sin parar
                </strong>
                <Source item={f.continuous.best} />
              </div>
            ) : (
              <p>Faltan tramos identificados como carrera continua.</p>
            )}
            <p>
              Caminar, detenerte o perder muestras interrumpe el tramo. Los
              minutos totales corriendo siguen en el historial.
            </p>
          </>
        )}
        {key === "drift" &&
          (f.halves ? (
            <>
              <div className="fe-line">
                <strong>
                  {decimal(f.halves.first)} → {decimal(f.halves.second)} ppm
                </strong>
                <Source item={f.drift.latest} />
              </div>
              <p>
                Pulso medio de cada mitad de un tramo de{" "}
                {duration(f.halves.seconds)} a ritmo y pendiente similares. El
                signo positivo indica que el pulso subió.
              </p>
            </>
          ) : (
            <p>
              Se necesitan al menos {f.minimumDriftSeconds / 60} minutos
              seguidos de carrera estable con pulso, velocidad y altitud. Las
              pausas, los piques y los huecos cortan el tramo.
            </p>
          ))}
        {(key === "recovery" || key === "regularity") &&
          (f.intervals ? (
            <Intervals
              session={f.intervals}
              recovery={key === "recovery"}
              seconds={f.recoverySeconds}
            />
          ) : (
            <p>No hay piques identificados en este período.</p>
          ))}
        {key === "zones" &&
          (z ? (
            <Zones zones={z} sessions={f.sessions} />
          ) : (
            <p>
              Los FIT del período no incluyen tiempos y límites de zonas
              cardíacas.
            </p>
          ))}
        {metric && (
          <>
            {metric.latest && (
              <div className="fe-line fe-stat">
                <span>
                  {key === "continuous"
                    ? "Último tramo máximo"
                    : key === "drift"
                      ? "Última diferencia"
                      : key === "regularity"
                        ? "Última dispersión"
                        : "Última caída mediana"}{" "}
                  ·{" "}
                  {key === "continuous"
                    ? duration(metric.latest.value)
                    : decimal(metric.latest.value) +
                      (key === "regularity" ? " %" : " ppm")}
                </span>
                <Source item={metric.latest} />
              </div>
            )}
            <small>
              {metric.valid} de {f.sessions} carreras FIT con medición. Cada
              carrera cuenta una vez.
            </small>
            <Support insight={metric.trend} />
          </>
        )}
      </div>
    </section>
  );
}
