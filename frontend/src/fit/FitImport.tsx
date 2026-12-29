import { useEffect, useRef, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import FitPanel from "./FitPanel";
import { ChevronRight, FileUp, Watch } from "lucide-react";
import { api, ApiError } from "../api";
import { dateLabel, decimal, duration } from "../format";
import type { Activity } from "../types";
import { decodeFit, type RunFit } from "./decode";
import "./fit.css";

type Match = Pick<
  Activity,
  | "id"
  | "date"
  | "durationSeconds"
  | "distanceKm"
  | "averageHeartRate"
  | "fitHash"
>;

function describe(a: Match) {
  return [
    dateLabel(a.date),
    duration(a.durationSeconds) + " min",
    a.distanceKm != null ? decimal(a.distanceKm, 2) + " km" : null,
    a.averageHeartRate != null ? a.averageHeartRate + " ppm" : null,
  ]
    .filter(Boolean)
    .join(" · ");
}
function difference(a: Match, fit: RunFit) {
  const { totalDurationSeconds: sec, distanceKm: km } = fit.summary;
  return (
    Math.abs(a.durationSeconds - sec) / sec +
    (km && a.distanceKm ? Math.abs(a.distanceKm - km) / km : 0)
  );
}

export default function FitImport({
  activity,
  onSaved,
  disabled = false,
}: {
  activity?: Activity;
  onSaved?: () => void;
  disabled?: boolean;
}) {
  const picker = useRef<HTMLInputElement>(null);
  const navigate = useNavigate();
  const [fit, setFit] = useState<RunFit>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [date, setDate] = useState("");
  const [commune, setCommune] = useState("");
  const [notes, setNotes] = useState("");
  const [matches, setMatches] = useState<Match[]>();
  const [choice, setChoice] = useState("");
  const [attempt, setAttempt] = useState(0);
  const [lookupFailed, setLookupFailed] = useState(false);

  useEffect(() => {
    if (!fit || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return;
    const controller = new AbortController();
    const id = setTimeout(() => {
      api<Match[]>("/activities/fit/matches", {
        method: "POST",
        body: JSON.stringify({ date, hash: fit.hash }),
        signal: controller.signal,
      })
        .then((rows) => {
          if (controller.signal.aborted) return;
          setMatches(
            rows.sort((a, b) => difference(a, fit) - difference(b, fit)),
          );
          if (!rows.length && !activity) setChoice("new");
        })
        .catch(() => {
          if (!controller.signal.aborted) setLookupFailed(true);
        });
    }, 250);
    return () => {
      clearTimeout(id);
      controller.abort();
    };
  }, [date, fit, activity, attempt]);

  function reset() {
    setFit(undefined);
    setError("");
    setNotes("");
    setCommune("");
    setMatches(undefined);
    setChoice("");
    setLookupFailed(false);
  }
  async function read(file: File) {
    reset();
    setBusy(true);
    try {
      if (file.size > 8 * 1024 * 1024)
        throw Error("El archivo supera los 8 MB.");
      const value = await decodeFit(await file.arrayBuffer());
      setDate(value.date);
      setFit(value);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo leer el archivo.");
    } finally {
      setBusy(false);
    }
  }
  const duplicate = matches?.find((a) => a.fitHash === fit?.hash);
  const selected = activity ?? matches?.find((a) => a.id === choice);
  async function save() {
    if (
      !fit ||
      busy ||
      !matches ||
      duplicate ||
      (!selected && choice !== "new")
    )
      return;
    setBusy(true);
    setError("");
    try {
      const result = await api<{ id: string }>("/activities/fit", {
        method: "POST",
        body: JSON.stringify({
          ...fit,
          date: selected?.date ?? date,
          commune: commune.trim() || null,
          notes: selected ? null : notes.trim() || null,
          targetId: selected?.id ?? null,
        }),
      });
      if (activity) {
        reset();
        onSaved?.();
      } else navigate("/activities/" + result.id, { replace: true });
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setError(
          "El archivo o la carrera ya tienen un vínculo. Revisa el registro antes de continuar.",
        );
        setMatches(undefined);
        setChoice("");
        setAttempt((n) => n + 1);
      } else
        setError(
          e instanceof ApiError
            ? e.message
            : "No se pudo confirmar el guardado. Revisa Actividades antes de reintentar.",
        );
    } finally {
      setBusy(false);
    }
  }
  const s = fit?.summary;
  const canSave =
    !!matches &&
    !busy &&
    !disabled &&
    (choice === "new" || !!selected) &&
    !selected?.fitHash;
  if (activity?.fitHash)
    return (
      <FitPanel
        key={activity.fitHash}
        id={activity.id}
        hash={activity.fitHash}
        commune={activity.commune}
      />
    );
  return (
    <section className="panel fit-box" aria-label="Carrera desde Garmin">
      <input
        ref={picker}
        type="file"
        hidden
        accept=".fit"
        aria-label="Archivo FIT"
        onChange={(e) => {
          const file = e.target.files?.[0];
          e.target.value = "";
          if (file) void read(file);
        }}
      />
      <div className="fit-heading">
        <span className="fit-icon">
          <Watch size={24} />
        </span>
        <div>
          <h2>{activity ? "Archivo de carrera" : "Carrera desde Garmin"}</h2>
          <p>
            {fit
              ? "Vista previa · " +
                fit.series.seconds.length.toLocaleString("es-CL") +
                " muestras"
              : "FIT de running · Hasta 8 MB · Sin guardar GPS"}
          </p>
        </div>
        <button
          type="button"
          disabled={busy || disabled}
          onClick={() => picker.current?.click()}
        >
          <FileUp size={16} />
          {fit ? "Cambiar archivo" : activity ? "Adjuntar FIT" : "Elegir FIT"}
        </button>
      </div>
      {error && (
        <p className="import-error" role="alert">
          {error}
        </p>
      )}
      {busy && !fit && <p role="status">Verificando el archivo…</p>}
      {fit && s && (
        <>
          <dl className="fit-stats">
            {[
              [
                "Distancia",
                s.distanceKm ? decimal(s.distanceKm, 2) + " km" : "—",
              ],
              ["Cronómetro", duration(s.totalDurationSeconds) + " min"],
              [
                "Pulso medio",
                s.averageHeartRate ? s.averageHeartRate + " ppm" : "—",
              ],
              ["Vueltas", String(s.laps.length)],
            ].map(([label, value]) => (
              <div key={label}>
                <dt>{label}</dt>
                <dd>{value}</dd>
              </div>
            ))}
          </dl>
          {duplicate ? (
            <p role="status">
              Este FIT ya está vinculado.{" "}
              <Link to={"/activities/" + duplicate.id}>Abrir carrera</Link>
            </p>
          ) : (
            <>
              <div className="fit-fields">
                <label>
                  Fecha del FIT
                  <input
                    type="date"
                    value={date}
                    required
                    disabled={busy || !!activity}
                    onChange={(e) => {
                      setMatches(undefined);
                      setChoice("");
                      setLookupFailed(false);
                      setError("");
                      setDate(e.target.value);
                    }}
                  />
                </label>
                <label>
                  Comuna (opcional)
                  <input
                    value={commune}
                    disabled={busy}
                    maxLength={100}
                    placeholder="Escribe la comuna"
                    onChange={(e) => setCommune(e.target.value)}
                  />
                </label>
              </div>
              {lookupFailed ? (
                <p role="alert">
                  No pudimos consultar las coincidencias.{" "}
                  <button
                    onClick={() => {
                      setLookupFailed(false);
                      setAttempt((n) => n + 1);
                    }}
                  >
                    Reintentar
                  </button>
                </p>
              ) : !matches ? (
                <p role="status">
                  {date ? "Buscando coincidencias…" : "Elige una fecha válida."}
                </p>
              ) : null}
              {!activity && !!matches?.length && (
                <fieldset className="fit-options" disabled={busy}>
                  <legend>¿Es una carrera que ya registraste?</legend>
                  <p>
                    Las del mismo día aparecen ordenadas por duración y
                    distancia.
                  </p>
                  {matches.map((a) => (
                    <label key={a.id}>
                      <input
                        type="radio"
                        name="target"
                        disabled={!!a.fitHash}
                        checked={choice === a.id}
                        onChange={() => setChoice(a.id)}
                      />
                      {describe(a)}
                      {a.fitHash ? " · Ya tiene FIT" : ""}
                    </label>
                  ))}
                  <label>
                    <input
                      type="radio"
                      name="target"
                      checked={choice === "new"}
                      onChange={() => setChoice("new")}
                    />
                    Es otra carrera
                  </label>
                </fieldset>
              )}
              {selected && (
                <div className="fit-note">
                  <strong>Registro actual</strong>
                  <p>
                    {describe({
                      ...selected,
                      distanceKm:
                        selected.distanceKm ?? activity?.running?.distanceKm,
                      averageHeartRate:
                        selected.averageHeartRate ??
                        activity?.running?.averageHeartRate,
                    })}
                  </p>
                  {date !== selected.date && (
                    <p>
                      <strong>Las fechas son distintas.</strong> Comprueba que
                      sea la misma salida.
                    </p>
                  )}
                  <p>
                    Se actualizarán las métricas con los datos válidos del FIT.
                    Se conservan la fecha del registro, tus notas y sensaciones.
                  </p>
                </div>
              )}
              {!selected && choice === "new" && (
                <label>
                  Notas (opcional)
                  <textarea
                    rows={2}
                    maxLength={10000}
                    disabled={busy}
                    value={notes}
                    onChange={(e) => setNotes(e.target.value)}
                  />
                </label>
              )}
            </>
          )}
          <div className="fit-actions">
            <button type="button" onClick={reset} disabled={busy}>
              Cancelar
            </button>
            {!duplicate && (
              <button
                type="button"
                className="primary"
                disabled={!canSave}
                onClick={save}
              >
                {busy
                  ? "Guardando…"
                  : selected
                    ? "Confirmar y vincular"
                    : "Guardar carrera"}
                <ChevronRight size={16} />
              </button>
            )}
          </div>
        </>
      )}
    </section>
  );
}
