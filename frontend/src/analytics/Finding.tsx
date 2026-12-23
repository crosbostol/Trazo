import { useState } from "react";
import { Link } from "react-router-dom";
import { ChevronDown, ArrowUpRight } from "lucide-react";
import { decimal, dateLabel } from "../format";
import { states, span, signed, headline, amount, topics } from "./display";
import type { Insight, Period, Spread } from "./types";

function Distribution({ data: s, label }: { data: Spread; label: string }) {
  return (
    <p>
      <b>{label}</b> · Mediana {decimal(s.median, 3)} · mitad central{" "}
      {decimal(s.q1, 3)} a {decimal(s.q3, 3)} · rango intercuartílico{" "}
      {decimal(s.iqr, 3)} · desviación absoluta mediana {decimal(s.mad, 3)} ·{" "}
      {s.outliers} valores extremos
    </p>
  );
}
const axes: Record<string, [string, string]> = {
  energy: ["Energía", "Ritmo (s/km)"],
  mood: ["Ánimo", "Ritmo (s/km)"],
  heart: ["RPE", "FC (ppm)"],
  climb: ["Ascenso (m/km)", "Ritmo (s/km)"],
  gap: ["Días sin registro", "Ritmo (s/km)"],
  duration: ["Minutos", "RPE"],
  frequency: ["Carreras previas", "Cambio (s/km)"],
};
export default function Finding({
  item: i,
  period: p,
}: {
  item: Insight;
  period: Period;
}) {
  const [expanded, setExpanded] = useState(false);
  const paired = [
    "run.pace",
    "run.heartRate",
    "run.cadence",
    "run.stride",
    "run.power",
    "gap.return",
  ].includes(i.code);
  const windows =
    (paired && i.code !== "gap.return") || i.code === "run.distance";
  const axis = i.unit === "ρ" ? axes[i.code.split(".")[1]] : undefined;
  const load = i.topic === "load";
  const insufficient = i.status === "Insufficient";
  const unit = i.unit.replace("/semana", "");
  return (
    <details
      className="ev-finding"
      data-code={i.code}
      onToggle={(e) => setExpanded(e.currentTarget.open)}
    >
      <summary>
        <span className="ev-row">
          <span className="ev-kicker">
            {load ? "Carga · últimos 7 días" : topics[i.topic]}
          </span>
          <ChevronDown size={17} />
        </span>
        <span className="ev-heading">{i.title}</span>
        <span className="ev-row">
          <strong>{headline(i)}</strong>
          <span className="ev-tag" data-status={i.status}>
            {states[i.status]}
          </span>
        </span>
        <span>
          {insufficient && !i.blocker
            ? "Aún faltan registros para interpretar este resultado."
            : i.interpretation}
        </span>
        {!insufficient && load && (
          <span className="ev-needs">
            Frente a {i.samples[1].valid} bloques previos de 7 días
          </span>
        )}
        {!insufficient && paired && (
          <span className="ev-needs">
            {i.samples[0].valid} {i.samples[0].unit} comparables
          </span>
        )}
        {load && p.selected.days < 7 && (
          <small>Incluye días anteriores al filtro.</small>
        )}
        {insufficient &&
          i.samples
            .filter((s) => s.missing > 0)
            .map((s) => (
              <span className="ev-needs" key={s.unit}>
                {s.unit} · {s.valid} de {s.minimum} ·{" "}
                {s.missing === 1 ? "falta 1" : "faltan " + s.missing}
              </span>
            ))}
      </summary>
      {expanded && (
        <div className="ev-explain">
          <b>{insufficient ? "Datos disponibles" : "Cómo se calculó"}</b>
          {windows && p.previous && p.recent ? (
            <p>
              Anterior · {span(p.previous)}
              <br />
              Reciente · {span(p.recent)}
            </p>
          ) : load ? (
            <p>
              7 días hasta {dateLabel(p.selected.to, true)} frente a bloques
              previos.
            </p>
          ) : (
            <p>{span(p.selected)}</p>
          )}
          {i.baseline != null && (
            <p>
              {load
                ? "Mediana previa"
                : i.code === "relation.strength"
                  ? "Sin fuerza previa"
                  : "Referencia"}{" "}
              · {amount(i.baseline, i.unit)}
            </p>
          )}
          {i.value != null && (
            <p>
              {i.weeklyValues.length
                ? "Tendencia"
                : axis
                  ? "Correlación"
                  : i.code === "relation.strength"
                    ? "Con fuerza previa"
                    : load
                      ? "Últimos 7 días"
                      : "Valor"}{" "}
              · {amount(i.value, i.unit)}
            </p>
          )}
          {i.difference != null && (
            <p>
              {paired ? "Mediana de cambios" : "Cambio"} ·{" "}
              {signed(i.difference, i.unit)}{" "}
              {i.changePercent != null &&
                "(" + signed(i.changePercent, "%") + ")"}
            </p>
          )}
          <p>
            {i.method} {i.criteria}{" "}
            {i.code === "load.rpe" &&
              "RPE es el esfuerzo que registraste, de 1 a 10."}
            {axis &&
              "El coeficiente ρ varía entre −1 y 1. Cerca de cero hay poca asociación entre los rangos. Un ritmo en menos segundos por kilómetro es más rápido."}
          </p>
          {i.samples.map((s) => (
            <p key={s.unit}>
              <b>
                {s.unit} · {s.valid} registros · mínimo {s.minimum}
              </b>
              <br />
              {s.available} disponibles · {s.excluded} descartados · {s.missing}{" "}
              pendientes
            </p>
          ))}
          {i.timeCoverage.map((t) => (
            <p key={t.group}>
              {t.group} · {t.days} días (mínimo {t.minimumDays}) · {t.weeks}{" "}
              semanas
              {t.missingDays > 0 && " · días pendientes " + t.missingDays}
            </p>
          ))}
          {i.distribution && (
            <Distribution
              data={i.distribution}
              label={
                axis?.[1] ??
                (paired
                  ? "Diferencias"
                  : load
                    ? "Bloques previos"
                    : "Distribución") +
                  " (" +
                  unit +
                  ")"
              }
            />
          )}
          {i.referenceDistribution && (
            <Distribution
              data={i.referenceDistribution}
              label={axis?.[0] ?? "Referencia (" + unit + ")"}
            />
          )}
          {i.sensitivity && (
            <p>
              {decimal(i.sensitivity.agreement * 100)} % de coincidencia en la
              dirección.{" "}
              {i.sensitivity.stable
                ? "El signo se mantiene al retirar observaciones."
                : "El signo es sensible a las observaciones incluidas."}
            </p>
          )}
          {i.limitations.map((x) => (
            <p key={x}>{x}</p>
          ))}
          {i.weeklyValues.length > 0 && (
            <details>
              <summary>Valores semanales</summary>
              {i.weeklyValues.map((w) => (
                <p key={w.monday}>
                  {dateLabel(w.monday)} · {amount(w.value, unit)} · {w.sessions}{" "}
                  sesiones
                </p>
              ))}
            </details>
          )}
          {!!i.evidence.length && (
            <>
              <b>Sesiones de referencia</b>
              {i.evidence.map((e) => (
                <div className="ev-proof" key={e.id}>
                  {e.comparedWith && e.comparedDate && (
                    <Link to={"/activities/" + e.comparedWith}>
                      {dateLabel(e.comparedDate)} ·{" "}
                      {e.comparedValue == null
                        ? "Regreso"
                        : amount(e.comparedValue, unit)}{" "}
                      <ArrowUpRight size={14} />
                    </Link>
                  )}
                  <Link to={"/activities/" + e.id}>
                    {dateLabel(e.date)} ·{" "}
                    {axis
                      ? axis[0] +
                        " " +
                        decimal(e.comparedValue, 2) +
                        " · " +
                        axis[1] +
                        " " +
                        decimal(e.value, 2)
                      : amount(e.value, unit)}
                    {i.code === "relation.strength" &&
                      (e.comparedValue
                        ? " · con fuerza"
                        : " · sin fuerza registrada")}
                    {e.outlier && " · extremo"}
                    <ArrowUpRight size={14} />
                  </Link>
                </div>
              ))}
            </>
          )}
        </div>
      )}
    </details>
  );
}
