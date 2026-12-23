import { useState } from "react";
import { Link } from "react-router-dom";
import {
  ArrowUpRight,
  Flag,
  Footprints,
  CalendarRange,
  Dumbbell,
  ChartNoAxesColumn,
} from "lucide-react";
import { dateLabel, decimal, duration } from "../format";
import { amount, signed, span, timeLabel } from "./display";
import Finding from "./Finding";
import type { Report } from "./types";

const fields: Record<string, string> = {
  duration: "Duración",
  energy: "Energía",
  mood: "Ánimo",
  rpe: "Esfuerzo percibido (RPE)",
  garminLoad: "Carga Garmin · carrera y caminata",
  walkingDistance: "Distancia caminando",
  distance: "Distancia de carrera",
  pace: "Ritmo de carrera",
  heartRate: "FC media de carrera",
  efficiency: "Eficiencia estimable",
  cadence: "Cadencia",
  stride: "Zancada",
  power: "Potencia",
  recoveryHeartRate: "FC de recuperación",
  runningTime: "Tiempo corriendo",
  walkingTime: "Tiempo caminando en carrera",
  movingTime: "Tiempo en movimiento",
  classifiedTime: "Tiempos de carrera y caminata",
  ascentPerKm: "Ascenso por km",
  runningRpe: "RPE en carrera",
  knownWeightSets: "Series con peso conocido",
};

function Breaks({ training }: { training: Report["training"] }) {
  const [running, setRunning] = useState(false);
  const [index, setIndex] = useState(0);
  const scope = running ? training.running : training.all;
  const gaps = scope.gaps.toReversed();
  const gap = gaps[index];
  return (
    <div className="ev-detail">
      <label>
        Historial
        <select
          value={running ? "run" : "all"}
          onChange={(e) => {
            setRunning(e.target.value === "run");
            setIndex(0);
          }}
        >
          <option value="all">Todos los deportes</option>
          <option value="run">Solo carrera</option>
        </select>
      </label>
      <p>
        {scope.activeDays} días activos · {scope.recordedWeeks} semanas con
        registros · {scope.daysSinceLast ?? "—"} días desde el último hasta el
        corte
      </p>
      {!gap ? (
        <p>No hay pausas entre fechas registradas en esta selección.</p>
      ) : (
        <>
          <label>
            Pausas entre registros
            <select
              value={index}
              onChange={(e) => setIndex(Number(e.target.value))}
            >
              {gaps.map((g, n) => (
                <option value={n} key={g.last}>
                  {g.daysWithoutRecord}{" "}
                  {g.daysWithoutRecord === 1 ? "día" : "días"} · regreso el{" "}
                  {dateLabel(g.return, true)}
                </option>
              ))}
            </select>
          </label>
          <div className="ev-subpanel">
            <h3>
              {gap.daysWithoutRecord}{" "}
              {gap.daysWithoutRecord === 1 ? "día" : "días"} sin registro
            </h3>
            <p>
              {gap.exclusion ??
                "Episodio independiente incluido en el análisis de pausas."}
            </p>
            <p>
              En los 7 días previos · {timeLabel(gap.priorWeek.minutes)} en{" "}
              {gap.priorWeek.sessions} sesiones. Racha previa de{" "}
              {gap.priorStreak} días.
            </p>
            <p>
              Carga percibida ·{" "}
              {amount(gap.priorWeek.perceivedLoad, "min × RPE")} (
              {gap.priorWeek.withRpe} con RPE). Esfuerzo mediano ·{" "}
              {decimal(gap.medianRpe)}.
            </p>
            <p>
              {gap.paceChange == null
                ? "No hay dos carreras comparables en los extremos de esta pausa."
                : "Cambio de ritmo al volver, a FC similar · " +
                  signed(gap.paceChange, "s/km")}
            </p>
            <div className="ev-row">
              <Link className="ev-link" to={"/activities/" + gap.before.id}>
                Antes · {dateLabel(gap.last)} ↗
              </Link>
              <Link className="ev-link" to={"/activities/" + gap.after.id}>
                Regreso · {dateLabel(gap.return)} ↗
              </Link>
            </div>
          </div>
        </>
      )}
      <p>
        Un hueco puede deberse a un registro incompleto. No permite atribuir la
        pausa a la carga.
      </p>
      <h3>Carga en bloques de 7 días</h3>
      <p>
        Cada bloque suma minutos × RPE de las sesiones con esfuerzo registrado.
        Garmin se muestra aparte. Los bloques pueden empezar antes del filtro y
        abarcan todos los deportes.
      </p>
      {training.loadBlocks.map((b) => (
        <div className="ev-entry" key={b.range.from}>
          <b>{span(b.range)}</b>
          <p>
            {decimal(b.totals.perceivedLoad)} min × RPE · {b.totals.withRpe} de{" "}
            {b.totals.sessions} sesiones con RPE · Garmin{" "}
            {decimal(b.totals.garminLoad)} ({b.totals.withGarmin} registros)
          </p>
        </div>
      ))}
    </div>
  );
}

function Endurance({ data: d }: { data: Report["endurance"] }) {
  return (
    <section className="panel ev-goals">
      <div className="ev-row">
        <h2>
          <Flag size={18} /> Camino a la maratón
        </h2>
        {d.longest && (
          <Link className="ev-link" to={"/activities/" + d.longest.id}>
            Máxima · {amount(d.longest.value, "km")}
            <ArrowUpRight size={15} />
          </Link>
        )}
      </div>
      <p className="ev-muted">
        Carreras que alcanzaron cada distancia en este período, incluidas las
        que tuvieron caminata.
      </p>
      <div className="ev-goal-grid">
        {d.milestones.map((m) => (
          <div className="ev-goal" key={m.km} data-hit={!!m.count}>
            <span>{amount(m.km, "km")}</span>
            <b>
              {m.count === 0
                ? "Sin registros"
                : m.count === 1
                  ? "1 vez"
                  : m.count + " veces"}
            </b>
            {m.latest && (
              <>
                <small>
                  {m.withWalking} con caminata · {m.unknownWalking} sin dato
                </small>
                <Link className="ev-link" to={"/activities/" + m.latest.id}>
                  Última · {dateLabel(m.latest.date)} ↗
                </Link>
              </>
            )}
          </div>
        ))}
      </div>
      <details>
        <summary>
          <Footprints size={16} /> Tiempo corriendo y caminatas
        </summary>
        <div className="ev-detail">
          <p>
            Tiempo corriendo ·{" "}
            {d.runningSeconds == null ? "—" : timeLabel(d.runningSeconds / 60)}{" "}
            · {amount(d.percentOfTotal, "%")} del tiempo total de las sesiones
            con ese dato.
          </p>
          <p>
            Proporción corriendo entre sesiones que distinguen carrera y
            caminata · {amount(d.percentOfClassified, "%")} del tiempo
            clasificado.
          </p>
          <p>
            {d.withWalking} con caminata · {d.withoutWalking} sin caminata ·{" "}
            {d.unknownWalking} sin dato.
          </p>
          <p>
            Tiempo sin clasificar · {duration(d.unclassifiedSeconds)}. Tiempo
            detenido · {duration(d.stoppedSeconds)} (min:s). Pueden solaparse.
          </p>
          <b>Últimas carreras</b>
          {d.latest.toReversed().map((r) => (
            <Link className="ev-link" key={r.id} to={"/activities/" + r.id}>
              {dateLabel(r.date, true)} · {amount(r.value, "km")} ↗
            </Link>
          ))}
        </div>
      </details>
    </section>
  );
}

const records = [
  ["heaviestWeight", "Mayor peso", "kg"],
  ["mostRepsAtAnyWeight", "Más repeticiones", "reps"],
  ["highestSetVolume", "Volumen de una serie", "kg"],
  ["highestSessionVolume", "Volumen de una sesión", "kg"],
] as const;
function Strength({ report: r }: { report: Report }) {
  const [index, setIndex] = useState(0);
  const s = r.strength;
  const ex = s.exercises[index];
  return (
    <div className="ev-detail">
      <p>
        {s.sessions} sesiones en {s.activeWeeks} semanas con fuerza. El volumen
        solo incluye repeticiones con peso conocido.
      </p>
      {!s.detailsRequested ? (
        <p>
          Marca «Detalle de fuerza» en los filtros y pulsa Aplicar para comparar
          ejercicios de este período.
        </p>
      ) : !ex ? (
        <p>Sin series de fuerza registradas en el período.</p>
      ) : (
        <>
          <label>
            Ejercicio · {s.exercises.length} de {s.exerciseCount} disponibles
            <select
              value={index}
              onChange={(e) => setIndex(Number(e.target.value))}
            >
              {s.exercises.map((x, n) => (
                <option key={x.name} value={n}>
                  {x.name}
                </option>
              ))}
            </select>
          </label>
          <p>
            {ex.sessions} sesiones · {ex.withWeight} de {ex.sets} series con
            peso · {amount(ex.volumeKg, "kg")} de volumen conocido.
          </p>
          <h3>Récords del período</h3>
          {records.map(([key, title, unit]) => {
            const best = ex.prs[key];
            return (
              <div className="ev-entry ev-row" key={key}>
                {title}
                {best ? (
                  <Link
                    className="ev-link"
                    to={"/activities/" + best.activityId}
                  >
                    {amount(best.value, unit)} · {dateLabel(best.date)} ↗
                  </Link>
                ) : (
                  "—"
                )}
              </div>
            );
          })}
          <Link
            className="ev-link"
            to={"/progress?" + new URLSearchParams({ exercise: ex.name })}
          >
            Historial completo de {ex.name} ↗
          </Link>
          {ex.comparisons.map((i) => (
            <Finding key={ex.name + i.code} item={i} period={r.period} />
          ))}
        </>
      )}
    </div>
  );
}
export default function Journal({ report: r }: { report: Report }) {
  return (
    <>
      {r.endurance.runs > 0 && <Endurance data={r.endurance} />}
      <section className="panel ev-groups ev-journal">
        <details>
          <summary>
            <CalendarRange size={18} /> Carga y días sin registro
          </summary>
          <Breaks training={r.training} />
        </details>
        {r.strength.sessions > 0 && (
          <details>
            <summary>
              <Dumbbell size={18} /> Sesiones de fuerza
            </summary>
            <Strength report={r} />
          </details>
        )}
        <details>
          <summary>
            <ChartNoAxesColumn size={18} /> Cobertura de datos
          </summary>
          <div className="ev-detail">
            <p>
              Registros válidos sobre el total al que corresponde cada dato. Un
              valor ausente se indica con —.
            </p>
            <div className="ev-coverage">
              {r.coverage
                .filter((c) => c.total > 0)
                .map((c) => (
                  <div key={c.field}>
                    <div className="ev-row">
                      <span>{fields[c.field] ?? c.field}</span>
                      <b>
                        {c.valid} / {c.total}
                      </b>
                    </div>
                    <div className="ev-line">
                      <i style={{ width: (100 * c.valid) / c.total + "%" }} />
                    </div>
                  </div>
                ))}
            </div>
          </div>
        </details>
      </section>
    </>
  );
}
