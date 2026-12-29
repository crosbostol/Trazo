import { useMemo, useState, useId, type PointerEvent } from "react";
import {
  Activity,
  ChevronRight,
  Footprints,
  HeartPulse,
  Mountain,
  Timer,
  Zap,
  ZoomIn,
  MoveHorizontal,
  Flag,
} from "lucide-react";
import {
  clock,
  km,
  pace,
  scaleFor,
  nearest,
  trace,
  zoom,
  type Series,
  type Lap,
  type Value,
  type WindowRange,
} from "./plot.ts";

const movements = [
  { key: "run", label: "Carrera", color: "var(--chart-primary)" },
  { key: "walk", label: "Caminata", color: "var(--info)" },
  { key: "stand", label: "Inactivo", color: "var(--warning)" },
];
const sections = ["Gráficos", "Vueltas", "Zonas"] as const;
const number = (v: number) => String(Math.round(v));
const meters = (v: number) => String(v / 10).replace(".", ",");
const isEffort = (l: Lap) =>
  l.intensity === "interval" || (l.intensity === "active" && l.step != null);
const lapTitle = (l: Lap) =>
  isEffort(l)
    ? "Pique"
    : ((
        {
          warmup: "Calentamiento",
          cooldown: "Vuelta a la calma",
          recovery: "Recuperación",
          rest: "Descanso",
        } as Record<string, string>
      )[l.intensity ?? ""] ?? "Carrera");

function tracks(s: Series) {
  return [
    {
      name: "Frecuencia cardíaca",
      values: s.bpm,
      unit: "ppm",
      format: number,
      color: "var(--error)",
      icon: HeartPulse,
    },
    {
      name: "Ritmo",
      values: s.speedMmS.map(pace),
      unit: "/km",
      format: clock,
      color: "var(--info)",
      icon: Timer,
      mode: "pace" as const,
    },
    {
      name: "Potencia",
      values: s.watts,
      unit: "W",
      format: number,
      color: "var(--strength)",
      icon: Zap,
    },
    {
      name: "Cadencia",
      values: s.cadence128.map((v) => (v == null ? null : v / 128)),
      unit: "pasos/min",
      format: number,
      color: "var(--warning)",
      icon: Footprints,
    },
    {
      name: "Altitud",
      values: s.altitudeDm,
      unit: "m",
      format: meters,
      color: "var(--chart-primary)",
      icon: Mountain,
    },
    {
      name: "Condición de rendimiento",
      values: s.field90,
      unit: "",
      format: (v: number) => (v > 0 ? "+" + v : String(v)),
      color: "var(--chart-secondary)",
      icon: Activity,
      mode: "step" as const,
    },
  ];
}

function ZoneCard({
  title,
  unit,
  z,
  total,
}: {
  title: string;
  unit: string;
  z: Series["heartZones"];
  total: number;
}) {
  if (!z)
    return (
      <section>
        <h3>{title}</h3>
        <p>El FIT no incluye estas zonas.</p>
      </section>
    );
  return (
    <section>
      <h3>
        {title} <small>· {unit}</small>
      </h3>
      {[z.belowMs, ...z.timeMs].map((t, i) => {
        const low = z.lowerBounds[i - 1],
          next = z.lowerBounds[i];
        const range =
          i === 0 ? "< " + next : next ? low + "–" + (next - 1) : low + "+";
        const pct = (100 * t) / total;
        return (
          <div className="fz-row" key={i}>
            <span>
              {i === 0 ? "Bajo Z1" : "Zona " + i}
              <small>{range}</small>
            </span>
            <div>
              <i
                style={{
                  width: Math.min(100, pct) + "%",
                  background:
                    [
                      "var(--text-muted)",
                      "var(--info)",
                      "var(--chart-primary)",
                      "var(--walking)",
                      "var(--warning)",
                      "var(--error)",
                    ][i] ?? "var(--chart-secondary)",
                }}
              />
            </div>
            <b>{clock(t / 1000)}</b>
            <small>{Math.round(pct)} %</small>
          </div>
        );
      })}
    </section>
  );
}

function LapList({ laps, select }: { laps: Lap[]; select: (l: Lap) => void }) {
  return (
    <div className="fl-list">
      {laps.length === 0 && <p>No hay vueltas en este archivo.</p>}
      {laps.map((l, i) => {
        const pace =
          l.distanceCm && l.timerMs
            ? clock((l.timerMs * 100) / l.distanceCm)
            : null;
        return (
          <button key={i} onClick={() => select(l)}>
            <span>{i + 1}</span>
            <span>
              <strong>{lapTitle(l)}</strong>
              <small>
                {l.distanceCm != null ? km(l.distanceCm, 3) + " km · " : ""}
                {clock(l.timerMs / 1000)}
              </small>
            </span>
            <span>
              <strong>{pace ? pace + " /km" : "—"}</strong>
              <small>
                {l.avgBpm != null ? l.avgBpm + " ppm" : "—"}
                {l.avgWatts != null ? " · " + l.avgWatts + " W" : ""}
              </small>
            </span>
            <ChevronRight size={16} />
          </button>
        );
      })}
    </div>
  );
}

export default function Explorer({ series: s }: { series: Series }) {
  const id = useId();
  const [tab, setTab] = useState<(typeof sections)[number]>("Gráficos");
  const [byDistance, setByDistance] = useState(false);
  const [focus, setFocus] = useState<(WindowRange & { label: string }) | null>(
    null,
  );
  const [index, setIndex] = useState(0);
  const scale = useMemo(
    () => scaleFor(s, focus ?? { start: 0, end: s.elapsedSeconds }, byDistance),
    [s, focus, byDistance],
  );
  const plots = useMemo(
    () =>
      tracks(s)
        .filter((track) => track.values.some((v) => v != null))
        .map((track) => ({
          ...track,
          ...trace(track.values, scale, track.mode),
        })),
    [s, scale],
  );
  const efforts = useMemo(() => s.laps.filter(isEffort), [s]);
  const position = nearest(scale.indices, index);
  const sample = scale.indices[position];
  const t = s.seconds[sample],
    cm = s.distanceCm[sample];
  const cursor = scale.fractions[position] * 100 + "%";
  const current = scale.pause.has(position)
    ? "Pausa"
    : movements.find((k) =>
        s.segments.some((x) => x.kind === k.key && x.start <= t && t <= x.end),
      )?.label;
  const totals = useMemo(
    () =>
      movements.map((m) => {
        const parts = s.segments.filter((seg) => seg.kind === m.key);
        if (!parts.length || parts.some((seg) => seg.timerMs == null))
          return null;
        return clock(
          parts.reduce((sum, seg) => sum + (seg.timerMs ?? 0), 0) / 1000,
        );
      }),
    [s],
  );
  const bands = useMemo(
    () =>
      efforts
        .map((l) => {
          const x = 1000 * scale.atTime(l.start);
          const width = 1000 * scale.atTime(l.end) - x;
          return width > 0 ? "M" + x + " 0h" + width + "v100H" + x + "Z" : "";
        })
        .join(""),
    [scale, efforts],
  );
  const bars = useMemo(() => {
    const items = s.segments.map((seg) => ({
      start: seg.start,
      end: seg.end + 1,
      color: movements.find((m) => m.key === seg.kind)?.color,
    }));
    for (let i = 0; i < s.pauseEdges.length; i += 2)
      items.push({
        start: s.pauseEdges[i],
        end: s.pauseEdges[i + 1],
        color: "var(--panel)",
      });
    return items
      .map((item) => ({
        color: item.color,
        left: scale.atTime(item.start),
        right: scale.atTime(item.end),
      }))
      .filter((b) => b.right > b.left);
  }, [scale, s]);
  function select(start: number, end: number, label: string, time: number) {
    const range = { start, end: Math.max(start + 1, end), label };
    if (!s.seconds.some((v) => v >= start && v <= end)) return;
    setFocus(range);
    setTab("Gráficos");
    setIndex(nearest(s.seconds, time));
    document.getElementById("fit-explorer")?.scrollIntoView({ block: "start" });
  }
  function point(e: PointerEvent<HTMLDivElement>) {
    const box = e.currentTarget.getBoundingClientRect();
    const ratio = Math.max(0, Math.min(1, (e.clientX - box.left) / box.width));
    setIndex(scale.indices[nearest(scale.fractions, ratio)]);
  }
  const interactions = {
    onPointerDown: (e: PointerEvent<HTMLDivElement>) => {
      e.currentTarget.setPointerCapture(e.pointerId);
      point(e);
    },
    onPointerMove: (e: PointerEvent<HTMLDivElement>) => {
      if (e.pointerType === "mouse" || e.buttons) point(e);
    },
  };
  function marker(y?: Value) {
    return (
      <span className="fx-marker" style={{ left: cursor }}>
        {y != null && <i style={{ top: y + "%" }} />}
      </span>
    );
  }
  const timeLabel = clock(t) + (cm != null ? " · " + km(cm, 3) + " km" : "");
  return (
    <div className="fx">
      <div
        className="fx-switch"
        role="group"
        aria-label="Sección de la carrera"
      >
        {sections.map((label) => (
          <button
            key={label}
            aria-pressed={label === tab}
            onClick={() => setTab(label)}
          >
            {label}
          </button>
        ))}
      </div>
      {tab === "Zonas" ? (
        <>
          <div className="fz-grid">
            <ZoneCard
              title="Frecuencia cardíaca"
              unit="ppm"
              z={s.heartZones}
              total={s.timerMs}
            />
            <ZoneCard
              title="Potencia"
              unit="W"
              z={s.powerZones}
              total={s.timerMs}
            />
          </div>
          <p>
            Porcentajes sobre {clock(s.timerMs / 1000)} de cronómetro. Los
            umbrales y tiempos provienen del FIT. Puede haber tiempo sin
            clasificar y diferencias por redondeo.
          </p>
        </>
      ) : tab === "Vueltas" ? (
        <>
          <p>Selecciona una vuelta para verla en los gráficos.</p>
          <LapList
            laps={s.laps}
            select={(l) =>
              select(
                l.start,
                l.end,
                "Vuelta " + (s.laps.indexOf(l) + 1),
                l.start,
              )
            }
          />
        </>
      ) : (
        <>
          <div className="fx-row fx-sub">
            <span>
              {s.seconds.length.toLocaleString("es-CL")} muestras ·{" "}
              {clock(s.timerMs / 1000)} de cronómetro
            </span>
            <div className="fx-switch" role="group" aria-label="Eje horizontal">
              <button
                aria-pressed={!scale.distance}
                onClick={() => setByDistance(false)}
              >
                Tiempo
              </button>
              <button
                disabled={!scale.canDistance}
                aria-pressed={scale.distance}
                onClick={() => setByDistance(true)}
              >
                Distancia
              </button>
            </div>
          </div>
          {!scale.canDistance && (
            <p>Distancia insuficiente o discontinua en este tramo.</p>
          )}
          {efforts.length > 0 && (
            <div className="fx-efforts" aria-label="Piques">
              {efforts.map((l, i) => (
                <button
                  key={i}
                  aria-pressed={focus?.label === "Pique " + (i + 1)}
                  onClick={() =>
                    select(
                      l.start,
                      Math.min(s.elapsedSeconds, l.end + 60),
                      "Pique " + (i + 1),
                      Math.round((l.start + l.end) / 2),
                    )
                  }
                >
                  <span>Pique {i + 1}</span>
                  <strong>
                    {l.distanceCm
                      ? Math.round(l.distanceCm / 100) + " m"
                      : clock(l.timerMs / 1000)}
                  </strong>
                </button>
              ))}
            </div>
          )}
          <div className="fx-scrub">
            <div className="fx-row">
              <strong>{timeLabel}</strong>
              <div className="fx-row">
                {s.elapsedSeconds > 120 && (
                  <button
                    aria-label="Ampliar dos minutos"
                    aria-pressed={focus?.label === "Zoom"}
                    onClick={() => {
                      const r = zoom(t, s.elapsedSeconds);
                      select(r.start, r.end, "Zoom", t);
                    }}
                  >
                    <ZoomIn size={16} />2 min
                  </button>
                )}
                {focus && <button onClick={() => setFocus(null)}>Todo</button>}
              </div>
            </div>
            {focus && (
              <small>
                {focus.label} · {clock(focus.start)} – {clock(focus.end)}
                {focus.label.startsWith("Pique")
                  ? " · Incluye hasta 1 min posterior"
                  : ""}
              </small>
            )}
            <input
              type="range"
              min={scale.low}
              max={scale.high}
              value={scale.x[position]}
              aria-label="Muestra de carrera"
              aria-valuetext={timeLabel}
              onKeyDown={(e) => {
                const delta =
                  e.key === "ArrowRight" || e.key === "ArrowUp"
                    ? 1
                    : e.key === "ArrowLeft" || e.key === "ArrowDown"
                      ? -1
                      : 0;
                if (delta) {
                  e.preventDefault();
                  setIndex(scale.indices[position + delta] ?? sample);
                }
              }}
              onChange={(e) =>
                setIndex(
                  scale.indices[nearest(scale.x, Number(e.target.value))],
                )
              }
            />
            <div className="fx-row fx-labels">
              {scale.labels.map((v, i) => (
                <span key={i}>
                  {v}
                  {scale.distance && i === 4 ? " km" : ""}
                </span>
              ))}
            </div>
          </div>
          {s.segments.length > 0 && (
            <div className="fx-track">
              <div className="fx-row">
                <h3>
                  <MoveHorizontal size={17} />
                  Movimiento
                </h3>
                <strong>{current ?? "—"}</strong>
              </div>
              <div className="fx-rail" {...interactions}>
                {bars.map((b, i) => (
                  <i
                    key={i}
                    style={{
                      left: b.left * 100 + "%",
                      width: (b.right - b.left) * 100 + "%",
                      background: b.color,
                    }}
                  />
                ))}
                {marker()}
              </div>
              <div className="fx-legend">
                {movements.map((m, i) => (
                  <span key={m.key}>
                    <i style={{ background: m.color }} />
                    {m.label}
                    {!focus && totals[i] && <b>{totals[i]}</b>}
                  </span>
                ))}
              </div>
            </div>
          )}
          {plots.map(({ icon: Icon, ...p }, i) => {
            const v = scale.pause.has(position) ? null : p.values[sample];
            const gradient = id + "-" + i;
            return (
              <div key={p.name} className="fx-track" style={{ color: p.color }}>
                <div className="fx-row">
                  <h3>
                    <Icon size={17} />
                    {p.name}
                    {p.mode === "step" ? " *" : ""}
                  </h3>
                  <strong>
                    {v != null ? (
                      <>
                        {p.format(v)} <small>{p.unit}</small>
                      </>
                    ) : (
                      "—"
                    )}
                  </strong>
                </div>
                {p.hasData ? (
                  <div className="fx-plot" {...interactions}>
                    <svg
                      viewBox="0 0 1000 100"
                      preserveAspectRatio="none"
                      aria-hidden="true"
                    >
                      {bands && (
                        <path d={bands} fill="var(--accent)" opacity=".08" />
                      )}
                      <defs>
                        <linearGradient
                          id={gradient}
                          x1="0"
                          y1="0"
                          x2="0"
                          y2="1"
                        >
                          <stop stopColor="currentColor" stopOpacity=".34" />
                          <stop
                            offset="1"
                            stopColor="currentColor"
                            stopOpacity=".025"
                          />
                        </linearGradient>
                      </defs>
                      <path d={p.area} fill={"url(#" + gradient + ")"} />
                      <path
                        d={p.line}
                        stroke="currentColor"
                        strokeWidth="1.7"
                        vectorEffect="non-scaling-stroke"
                        strokeLinecap="round"
                        strokeLinejoin="round"
                        fill="none"
                      />
                    </svg>
                    {marker(p.coordinates[position])}
                  </div>
                ) : (
                  <p>Sin muestras en este tramo.</p>
                )}
                {p.hasData && (
                  <div className="fx-row fx-caption">
                    <span>
                      {p.min === p.max
                        ? p.clipped
                          ? "Escala hasta"
                          : "Constante"
                        : p.mode === "pace"
                          ? "Más rápido"
                          : "Mín."}{" "}
                      {p.format(p.min)}
                    </span>
                    {p.max !== p.min && (
                      <span>
                        {p.mode === "pace"
                          ? p.clipped
                            ? "Escala hasta"
                            : "Más lento"
                          : "Máx."}{" "}
                        {p.format(p.max)}
                      </span>
                    )}
                  </div>
                )}
              </div>
            );
          })}
          {!plots.length && !s.segments.length && (
            <p>Este FIT no tiene series disponibles para graficar.</p>
          )}
          <div className="fx-footnote">
            <Flag size={16} />
            <p>
              Tiempo transcurrido desde la salida. Los huecos indican pausas o
              muestras ausentes.
              {efforts.length > 0 ? " Las franjas resaltan los piques." : ""}
              {plots.some((p) => p.clipped)
                ? " La escala de ritmo se limita a 30 min/km. El cursor muestra el valor original."
                : ""}
              {plots.some((p) => p.mode === "step")
                ? " * Condición de rendimiento provisional según el campo 90 del FIT."
                : ""}
            </p>
          </div>
        </>
      )}
    </div>
  );
}
