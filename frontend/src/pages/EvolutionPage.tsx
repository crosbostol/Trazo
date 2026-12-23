import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { CalendarDays, ArrowRight } from "lucide-react";
import { LoadState, PageTitle } from "../components";
import { santiagoToday } from "../dashboardPeriod";
import { useApi } from "../useApi";
import ProgressTabs from "../analytics/ProgressTabs";
import {
  weeksEnding,
  validate,
  span,
  query,
  type Selection,
} from "../analytics/display";
import type { Report } from "../analytics/types";
import Overview from "../analytics/Overview";
import "../analytics/evolution.css";

function Filters({
  selection,
  today,
  apply,
}: {
  selection: Selection;
  today: string;
  apply: (s: Selection) => void;
}) {
  const [draft, setDraft] = useState(selection);
  const [custom, setCustom] = useState(
    !([12, 24] as const).some(
      (n) =>
        selection.to === today && selection.from === weeksEnding(today, n).from,
    ),
  );
  const error = validate(draft, today);
  const changed = query(selection) !== query(draft);
  return (
    <form
      className="ev-filter"
      onSubmit={(event) => {
        event.preventDefault();
        if (!error && changed) apply(draft);
      }}
    >
      <div
        className="ev-choices"
        role="group"
        aria-label="Período de evolución"
      >
        {([12, 24] as const).map((n) => (
          <button
            key={n}
            type="button"
            aria-pressed={!custom && draft.from === weeksEnding(today, n).from}
            onClick={() => {
              setCustom(false);
              setDraft({ ...draft, ...weeksEnding(today, n) });
            }}
          >
            {n} semanas
          </button>
        ))}
        <button
          type="button"
          aria-pressed={custom}
          onClick={() => setCustom(true)}
        >
          Personalizado
        </button>
      </div>
      {custom && (
        <div className="ev-dates">
          {(["from", "to"] as const).map((k) => (
            <label key={k}>
              {k === "from" ? "Desde" : "Hasta"}
              <input
                type="date"
                value={draft[k]}
                required
                max={today}
                onChange={(e) => setDraft({ ...draft, [k]: e.target.value })}
              />
            </label>
          ))}
        </div>
      )}
      <label className="ev-check">
        <input
          type="checkbox"
          checked={draft.strength}
          onChange={(e) => setDraft({ ...draft, strength: e.target.checked })}
        />
        Detalle de fuerza
      </label>
      <button className="primary" disabled={!changed || !!error}>
        Aplicar
        <ArrowRight size={15} />
      </button>
      {error && <p role="alert">{error}</p>}
    </form>
  );
}
function Results({ selection }: { selection: Selection }) {
  const { data, error, reload } = useApi<Report>(
    "/analytics?" + query(selection),
  );
  if (!data) return <LoadState error={error} retry={reload} />;
  if (!data.totals.sessions)
    return (
      <section className="panel ev-empty">
        <CalendarDays />
        <h2>Sin sesiones en este período</h2>
        <p>Prueba otras fechas o añade una actividad para ver tu evolución.</p>
        <Link className="button primary" to="/activities/new">
          Registrar actividad
        </Link>{" "}
        <Link className="button" to="/import">
          Importar
        </Link>
      </section>
    );
  return <Overview report={data} />;
}
export default function EvolutionPage() {
  const [params, setParams] = useSearchParams();
  const [today] = useState(() => santiagoToday());
  const initial = weeksEnding(today, 12);
  const selection = {
    from: params.get("from") ?? initial.from,
    to: params.get("to") ?? initial.to,
    strength: params.get("includeStrength") === "true",
  };
  const key = query(selection);
  const invalid = validate(selection, today);
  return (
    <div className="evolution">
      <PageTitle
        eyebrow="PROGRESO · TU HISTORIAL"
        title="Evolución"
        description="Tu constancia, tu carga y los cambios que muestran tus sesiones."
      >
        <ProgressTabs />
      </PageTitle>
      <Filters
        key={key}
        today={today}
        selection={selection}
        apply={(value) => setParams(query(value))}
      />
      {!invalid && (
        <>
          <p className="ev-period">
            <CalendarDays size={15} />
            {span(selection)}
            {selection.strength && " · Con fuerza detallada"}
          </p>
          <Results key={key} selection={selection} />
        </>
      )}
    </div>
  );
}
