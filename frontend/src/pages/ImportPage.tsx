import FitImport from "../fit/FitImport";
import ImportGuide from "./ImportGuide";
import {
  Fragment,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { useNavigate } from "react-router-dom";
import { FileInput, CircleAlert, Copy, LocateFixed } from "lucide-react";
import { api, ApiError } from "../api";
import { ImportDraftContext } from "../importDraft";
import { copyText } from "../clipboard";
import {
  copySummary,
  ImportErrors,
  locateIssues,
  type ImportIssue,
} from "../importIssues";
import { useApi } from "../useApi";
import type { Activity, ActivityType } from "../types";
import type { DatabaseInfo } from "../DatabaseBadge";
import { PageTitle, SectionHeading } from "../components";
import {
  dateLabel,
  decimal,
  duration,
  typeLabel,
  activityLabel,
} from "../format";
import {
  field,
  formatActivityJson,
  updateSubjective,
  validateActivityJson,
} from "../importActivity";
import { subjectiveScales } from "../subjective";

export default function ImportPage() {
  const draft = useContext(ImportDraftContext);
  const [source, updateSource] = useState(() => draft?.read() ?? "");
  const editor = useRef<HTMLTextAreaElement>(null);
  const alert = useRef<HTMLElement>(null);
  const [issues, setIssues] = useState<ImportIssue[]>([]);
  const located = useMemo(() => locateIssues(source, issues), [source, issues]);
  const [copyStatus, setCopyStatus] = useState("");
  function setSource(text: string) {
    draft?.write(text);
    updateSource(text);
    setIssues([]);
    setCopyStatus("");
    setConfirming(false);
  }
  async function copyErrors() {
    try {
      await copyText(copySummary(located));
      setCopyStatus("Errores copiados. No se incluyeron valores ni notas.");
    } catch {
      setCopyStatus("No se pudo copiar. Revisa los permisos del portapapeles.");
    }
  }
  function locate(offset: number) {
    const area = editor.current;
    if (!area) return;
    area.focus({ preventScroll: true });
    area.setSelectionRange(offset, Math.min(source.length, offset + 1));
    area.scrollIntoView({ block: "center" });
    // Use a mirror to account for soft wraps as well as line breaks.
    const mirror = area.cloneNode(false) as HTMLTextAreaElement;
    mirror.removeAttribute("id");
    mirror.style.cssText =
      "position:fixed;visibility:hidden;min-height:0;height:0;width:" +
      area.offsetWidth +
      "px";
    mirror.value = source.slice(0, offset);
    area.after(mirror);
    area.scrollTop = Math.max(0, mirror.scrollHeight - area.clientHeight / 2);
    mirror.remove();
  }
  const [preview, setPreview] = useState<Record<string, unknown> | null>(null);
  const [error, setError] = useState("");
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    if (error || issues.length) {
      alert.current?.focus({ preventScroll: true });
      alert.current?.scrollIntoView({ block: "start" });
    }
  }, [error, issues]);
  function report(e: unknown) {
    const list =
      e instanceof ImportErrors || e instanceof ApiError ? e.issues : [];
    setIssues(list);
    setCopyStatus("");
    setConfirming(false);
    if (list.length) {
      setError("");
      return;
    }
    const uncertain =
      !(e instanceof ApiError) || (e.status >= 500 && e.status !== 503);
    const message =
      e instanceof ApiError
        ? e.message
        : "No se pudo confirmar la respuesta del servidor. Comprueba la conexión.";
    setError(
      message +
        (uncertain
          ? " Revisa Actividades antes de reintentar para evitar duplicados."
          : ""),
    );
  }
  const sending = useRef(false);
  const navigate = useNavigate();
  const {
    data: database,
    error: databaseError,
    reload,
  } = useApi<DatabaseInfo>("/database-info");
  const read = (name: string) => field(preview, name);
  const details = read(
    String(read("type")).toLowerCase() === "walking" ? "walking" : "running",
  );
  const metric = (name: string) => {
    const value = field(details, name);
    return typeof value === "number" && Number.isFinite(value) ? value : null;
  };
  const type = Object.keys(typeLabel).find(
    (t) => t.toLowerCase() === String(read("type")).toLowerCase(),
  ) as ActivityType | undefined;
  const name = type
    ? activityLabel({
        type,
        activitySubtype:
          typeof read("activitySubtype") === "string"
            ? String(read("activitySubtype")).trim()
            : null,
      })
    : "";
  function edit(text: string) {
    setSource(text);
    setPreview(null);
    setError("");
  }
  function validate() {
    try {
      setPreview(validateActivityJson(source));
      setIssues([]);
      setError("");
      setConfirming(false);
    } catch (e) {
      setPreview(null);
      report(e);
    }
  }
  function format() {
    try {
      setSource(formatActivityJson(source));
      setError("");
    } catch (e) {
      report(e);
    }
  }
  function subjective(name: string, value: number | string | null) {
    try {
      const text = updateSubjective(source, name, value);
      setSource(text);
      setPreview(validateActivityJson(text));
      setError("");
    } catch (e) {
      report(e);
    }
  }
  async function save() {
    if (!preview || !confirming || !database || sending.current) return;
    sending.current = true;
    setBusy(true);
    setError("");
    try {
      // Keep every numeric token intact, particularly inside rawPayload.
      const activity = await api<Activity>("/activities", {
        method: "POST",
        body: source,
      });
      draft?.write("");
      navigate(`/activities/${activity.id}`, { replace: true });
    } catch (e) {
      report(e);
    } finally {
      sending.current = false;
      setBusy(false);
    }
  }
  return (
    <>
      <PageTitle
        eyebrow="CADA SESIÓN CUENTA"
        title="Importar actividad"
        description="Elige un FIT de carrera o pega tu registro en JSON."
      />
      <FitImport disabled={busy || !database} />
      <div className="activity-form import-form">
        <section className="panel">
          <SectionHeading
            title="Tu registro"
            subtitle="Una actividad en JSON · el mismo formato del registro de actividades"
          />
          <ImportGuide />
          <label htmlFor="activity-json">JSON de la actividad</label>
          <textarea
            ref={editor}
            id="activity-json"
            aria-invalid={issues.length > 0}
            aria-describedby={issues.length ? "import-problems" : undefined}
            className="import-source"
            rows={14}
            spellCheck={false}
            value={source}
            disabled={busy}
            onChange={(e) => edit(e.target.value)}
            placeholder={
              '{\n  "date": "2026-09-22",\n  "type": "Running",\n  "durationSeconds": 1800,\n  "running": { "distanceKm": 5 }\n}'
            }
          />
          <p className="import-hint">
            Validar y formatear ocurre en tu navegador. No se envía el registro
            hasta que confirmes.
          </p>
          <div className="form-actions">
            <button
              type="button"
              onClick={format}
              disabled={busy || !source.trim()}
            >
              Formatear JSON
            </button>
            <button
              type="button"
              className="primary"
              onClick={validate}
              disabled={busy || !source.trim()}
            >
              Validar
            </button>
          </div>
        </section>
        {(error || issues.length > 0) && (
          <section
            className="panel import-problems"
            ref={alert}
            tabIndex={-1}
            id="import-problems"
            aria-label="Revisión del registro"
          >
            {error ? (
              <p className="import-error" role="alert">
                {error}
              </p>
            ) : (
              <>
                <h2 role="alert">
                  <CircleAlert size={20} />
                  {issues.length === 1
                    ? "Revisa este campo"
                    : "Revisa estos " + issues.length + " errores"}
                </h2>
                <p className="import-hint">
                  Tu JSON sigue intacto. Corrige el registro y vuelve a validar.
                  {issues.length >= 50
                    ? " Se muestran los primeros 50 errores."
                    : ""}
                </p>
                <ol>
                  {located.map((issue, i) => (
                    <li key={i}>
                      <code>
                        {issue.path === "$"
                          ? "Documento JSON"
                          : issue.path.split(".").map((part, index) => (
                              <Fragment key={index}>
                                {index > 0 && (
                                  <>
                                    .<wbr />
                                  </>
                                )}
                                {part}
                              </Fragment>
                            ))}
                      </code>
                      <p>
                        {issue.message}
                        {issue.received != null &&
                        Number.isFinite(issue.received)
                          ? " Recibido: " + issue.received + "."
                          : ""}
                      </p>
                      {!!issue.relatedPaths?.length && (
                        <small>
                          También revisa {issue.relatedPaths.join(", ")}
                        </small>
                      )}
                      {issue.offset !== undefined && (
                        <button
                          type="button"
                          onClick={() => locate(issue.offset!)}
                        >
                          <LocateFixed size={16} /> Ir a la línea {issue.line}
                          {issue.column ? " · col. " + issue.column : ""}
                        </button>
                      )}
                    </li>
                  ))}
                </ol>
                <button
                  className="copy-issues"
                  type="button"
                  onClick={copyErrors}
                >
                  <Copy size={16} />
                  Copiar errores para ChatGPT
                </button>
                {copyStatus && (
                  <p role="status" className="import-hint">
                    {copyStatus}
                  </p>
                )}
              </>
            )}
          </section>
        )}
        {preview && type && (
          <>
            <section className="panel" aria-label="Vista previa">
              <SectionHeading
                title="Vista previa"
                subtitle="Estructura comprobada. Al guardar se verifican todas las reglas de integridad."
              />
              <dl className="import-preview">
                <div>
                  <dt>Actividad</dt>
                  <dd>{name}</dd>
                </div>
                <div>
                  <dt>Fecha</dt>
                  <dd>{dateLabel(String(read("date")), true)}</dd>
                </div>
                <div>
                  <dt>Duración</dt>
                  <dd>{duration(Number(read("durationSeconds")))} min</dd>
                </div>
                {(type === "Running" || type === "Walking") && (
                  <>
                    <div>
                      <dt>Distancia</dt>
                      <dd>{decimal(metric("distanceKm"), 2)} km</dd>
                    </div>
                    <div>
                      <dt>Ritmo</dt>
                      <dd>{duration(metric("averagePaceSecondsPerKm"))} /km</dd>
                    </div>
                    <div>
                      <dt>FC media / máxima</dt>
                      <dd>
                        {decimal(metric("averageHeartRate"), 0)} /{" "}
                        {decimal(metric("maxHeartRate"), 0)} lpm
                      </dd>
                    </div>
                    <div>
                      <dt>Training Effect · aeróbico</dt>
                      <dd>{decimal(metric("aerobicTrainingEffect"), 1)}</dd>
                    </div>
                    <div>
                      <dt>Training Effect · anaeróbico</dt>
                      <dd>{decimal(metric("anaerobicTrainingEffect"), 1)}</dd>
                    </div>
                  </>
                )}
              </dl>
              {type === "Strength" && (
                <ul className="import-exercises">
                  {(read("exercises") as unknown[]).map((exercise, index) => (
                    <li key={index}>
                      {String(field(exercise, "exerciseName"))} ·{" "}
                      {(field(exercise, "sets") as unknown[]).length} sets
                    </li>
                  ))}
                </ul>
              )}
              {typeof read("notes") === "string" && (
                <p className="import-hint">{String(read("notes"))}</p>
              )}
              <p className="import-hint">
                {read("rawPayload") == null
                  ? "Sin payload original."
                  : "Payload original incluido; se conserva sin reinterpretar sus números."}
              </p>
            </section>
            <section className="panel">
              <SectionHeading
                title="Cómo te sentiste"
                subtitle="Puedes completar tus sensaciones antes de guardar. El JSON se actualiza aquí mismo."
              />
              <div className="form-grid">
                {subjectiveScales.map((scale) => (
                  <label key={scale.name}>
                    {scale.label}
                    <select
                      value={
                        read(scale.name) == null ? "" : String(read(scale.name))
                      }
                      disabled={busy}
                      onChange={(e) =>
                        subjective(
                          scale.name,
                          e.target.value ? Number(e.target.value) : null,
                        )
                      }
                    >
                      <option value="">Sin registrar</option>
                      {scale.values.map((label, index) => (
                        <option key={index} value={index + 1}>
                          {index + 1} · {label}
                        </option>
                      ))}
                    </select>
                  </label>
                ))}
              </div>
              <label>
                Notas sobre tus sensaciones
                <textarea
                  rows={3}
                  maxLength={10000}
                  disabled={busy}
                  value={String(read("subjectiveNotes") ?? "")}
                  onChange={(e) =>
                    subjective("subjectiveNotes", e.target.value || null)
                  }
                />
              </label>
            </section>
            <section className="panel import-confirm">
              <p>
                Destino:{" "}
                <strong>
                  {database
                    ? `${database.database} · ${database.isDemo ? "Demo" : "Registro personal"}`
                    : "Comprobando conexión…"}
                </strong>
              </p>
              {database?.hasLegacySeedHistory && (
                <p className="warning">
                  Esta base conserva historial del MVP anterior y puede incluir
                  ejemplos. Revisa el procedimiento de base real limpia del
                  README antes de mezclar datos.
                </p>
              )}
              {databaseError && (
                <p className="error">
                  No se pudo comprobar la base.{" "}
                  <button onClick={reload}>Reintentar</button>
                </p>
              )}
              {confirming ? (
                <div role="group" aria-label="Confirmar importación">
                  <p>
                    Se guardará una actividad de {name} del{" "}
                    {dateLabel(String(read("date")), true)}. Revisa que no la
                    hayas importado antes.
                  </p>
                  <div className="form-actions">
                    <button
                      onClick={() => setConfirming(false)}
                      disabled={busy}
                    >
                      Volver a revisar
                    </button>
                    <button
                      className="primary"
                      onClick={save}
                      disabled={busy || !database}
                    >
                      {busy ? "Importando…" : "Confirmar y guardar"}
                    </button>
                  </div>
                </div>
              ) : (
                <button
                  className="primary"
                  onClick={() => setConfirming(true)}
                  disabled={!database || busy}
                >
                  <FileInput size={17} /> Importar actividad
                </button>
              )}
            </section>
          </>
        )}
      </div>
    </>
  );
}
