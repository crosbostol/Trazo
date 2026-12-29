import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { ChartSpline, ChevronDown } from "lucide-react";
import { api } from "../api";
import type { Series } from "./plot";
import "./charts.css";

const Explorer = lazy(() => import("./Explorer"));

export default function FitPanel({
  id,
  hash,
  commune,
}: {
  id: string;
  hash: string;
  commune?: string | null;
}) {
  const [open, setOpen] = useState(false);
  const [series, setSeries] = useState<Series>();
  const [error, setError] = useState(false);
  const pending = useRef<AbortController | null>(null);
  useEffect(() => () => pending.current?.abort(), []);
  async function load() {
    if (series || pending.current) return;
    const controller = new AbortController();
    pending.current = controller;
    setError(false);
    try {
      const result = await api<Series>("/activities/fit/" + id, {
        headers: { "X-Fit-Hash": hash },
        signal: controller.signal,
      });
      if (result.version !== 1 || !result.seconds?.length) throw Error();
      setSeries(result);
    } catch {
      if (!controller.signal.aborted) setError(true);
    } finally {
      pending.current = null;
    }
  }
  return (
    <section className="panel fit-panel" aria-label="Detalle del FIT">
      <button
        className="fit-toggle"
        aria-controls="fit-explorer"
        aria-expanded={open}
        onClick={() => {
          setOpen(!open);
          if (!open) void load();
        }}
      >
        <span className="fit-icon">
          <ChartSpline size={24} />
        </span>
        <span>
          <strong>Gráficos de carrera</strong>
          <small>FIT vinculado{commune && " · " + commune}</small>
        </span>
        <ChevronDown aria-hidden size={20} />
      </button>
      <div hidden={!open} id="fit-explorer">
        {open && error ? (
          <div role="alert" className="fit-notice">
            No se pudieron cargar las muestras.{" "}
            <button onClick={load}>Reintentar</button>
          </div>
        ) : series ? (
          <Suspense
            fallback={<p className="fit-notice">Preparando gráficos…</p>}
          >
            <Explorer series={series} />
          </Suspense>
        ) : open ? (
          <p className="fit-notice" role="status">
            Leyendo muestras…
          </p>
        ) : null}
      </div>
    </section>
  );
}
