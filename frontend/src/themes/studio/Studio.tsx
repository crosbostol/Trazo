import {
  useImperativeHandle,
  type Ref,
  useEffect,
  useRef,
  useState,
} from "react";
import {
  ArrowLeft,
  BookOpen,
  Check,
  Dices,
  Expand,
  LibraryBig,
  Minimize2,
  Pause,
  Play,
  Undo2,
} from "lucide-react";
import { useTheme } from "../themeContext";
import { presetPreference, type Preference } from "../preference";
import { generatorFor } from "../procedural/catalog";
import { inspectDesign, type Design } from "../procedural/design";
import { ProceduralPattern } from "../procedural/ProceduralBackdrop";
import { single, surprise, type Draft } from "./composer";
import { maxName, saveEntry, type Entry, type NamedDesign } from "./library";
import Controls from "./Controls";
import Library from "./DesignLibrary";
import "./studio.css";

// Coalesce rapid slider updates. Keep the last valid frame until its replacement is ready.
function LivePattern({ design }: { design: Design }) {
  const [frame, setFrame] = useState(design);
  useEffect(() => {
    const handle = requestAnimationFrame(() => setFrame(design));
    return () => cancelAnimationFrame(handle);
  }, [design]);
  return <ProceduralPattern design={frame} animated framed />;
}

export default function Studio({
  ref,
  back,
  confirm,
}: {
  ref: Ref<{ leave: () => void }>;
  back: () => void;
  confirm: (preference: Preference) => void;
}) {
  const { appearance, saved, apply, preview, showDesign, reduced } = useTheme();
  const [draft, setDraft] = useState<Draft>(() => ({
    palette: appearance.palette,
    design: single("rose"),
  }));
  const [name, setName] = useState("");
  const [source, setSource] = useState<Entry>();
  const [locks, setLocks] = useState(new Set<string>());
  const [previous, setPrevious] = useState<Draft>();
  const [view, setView] = useState<"edit" | "library" | "full" | "diary">(
    "edit",
  );
  const [hidden, setHidden] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  const [initial, setInitial] = useState(appearance);
  const controls = useRef<HTMLDivElement>(null);
  const title = useRef<HTMLHeadingElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const full = view === "full" || view === "diary";
  const primary = generatorFor(draft.design.layers[0].family);
  useEffect(() => () => showDesign(undefined), [showDesign]);
  useEffect(() => {
    title.current?.focus({ preventScroll: true });
  }, [view]);

  function change(next: Draft) {
    try {
      inspectDesign(next.design);
      setDraft(next);
      setMessage("");
      setError("");
      setPrevious(undefined);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Revisa los parámetros.");
    }
  }
  function reset(next: Draft) {
    change(next);
    setLocks(new Set());
    setRevision((v) => v + 1);
    if (controls.current) controls.current.scrollTop = 0;
  }
  function roll() {
    try {
      const next = surprise(draft, locks);
      change(next);
      setPrevious(draft);
    } catch (err) {
      if (err instanceof Error) setError(err.message);
    }
  }
  function toggle(key: string) {
    const next = new Set(locks);
    if (next.has(key)) next.delete(key);
    else next.add(key);
    setLocks(next);
  }
  function activate(entry: Entry) {
    confirm({
      ...appearance,
      palette: draft.palette,
      background: { kind: "custom", id: entry.id },
    });
  }
  function save(activateNow: boolean) {
    if (!name.trim()) {
      input.current?.focus();
      setError("Escribe un nombre para guardar el diseño.");
      return;
    }
    try {
      const entry = saveEntry({ name, design: draft.design }, source);
      setSource(entry);
      setName(entry.name);
      setError("");
      setMessage("Guardado en este navegador.");
      if (activateNow) activate(entry);
    } catch (err) {
      if (err instanceof Error) setError(err.message);
    }
  }
  function edit(item: NamedDesign, entry?: Entry) {
    reset({ palette: draft.palette, design: item.design });
    setSource(entry);
    setName(item.name);
    setView("edit");
    if (entry) setMessage("Editando «" + entry.name + "».");
    if (!entry) setMessage("Importado. Guarda para añadirlo a tu biblioteca.");
  }
  function remove(item: Entry) {
    if (item.id === source?.id) setSource(undefined);
    if (item.id === saved.background.id) {
      const next = presetPreference(saved.palette, saved.paused);
      apply(next);
      setInitial(next);
    }
  }
  function display(next: "edit" | "full" | "diary") {
    setHidden(false);
    showDesign(next === "diary" ? draft.design : undefined);
    preview({
      ...appearance,
      palette: next === "diary" ? draft.palette : initial.palette,
    });
    setView(next);
  }
  function leave() {
    if (full) display("edit");
    else if (view === "library") setView("edit");
    else {
      preview(initial);
      back();
    }
  }

  useImperativeHandle(ref, () => ({ leave }));
  const previewButtons = (
    <>
      <button
        title={view === "diary" ? "Ver solo el fondo" : "Ver en el diario"}
        aria-label={view === "diary" ? "Ver solo el fondo" : "Ver en el diario"}
        onClick={() => display(view === "diary" ? "full" : "diary")}
      >
        <BookOpen size={18} />
      </button>
      <button
        title={full ? "Volver al editor" : "Pantalla completa"}
        aria-label={full ? "Volver al editor" : "Pantalla completa"}
        onClick={() => display(full ? "edit" : "full")}
      >
        {full ? <Minimize2 size={18} /> : <Expand size={18} />}
      </button>
    </>
  );
  return (
    <div className={"studio studio-" + view} data-theme={draft.palette}>
      {full && (
        <div className="full-stage">
          <h2 id="studio-title" ref={title} tabIndex={-1} className="sr-only">
            Vista del diseño
          </h2>
          {view === "full" && (
            <ProceduralPattern design={draft.design} animated framed />
          )}
          <button
            className="stage-toggle"
            aria-label={hidden ? "Mostrar controles" : "Ocultar controles"}
            onClick={() => setHidden(!hidden)}
          />
          {!hidden && <div className="stage-actions">{previewButtons}</div>}
        </div>
      )}
      {!full && (
        <div className="studio-bar">
          <button
            aria-label={
              view === "edit" ? "Volver a Apariencia" : "Volver al editor"
            }
            onClick={leave}
          >
            <ArrowLeft size={19} />
          </button>
          <h2 id="studio-title" tabIndex={-1} ref={title}>
            {view === "edit" ? "Crea tu Trazo" : "Biblioteca"}
          </h2>
          {view === "edit" && (
            <button onClick={() => setView("library")}>
              <LibraryBig size={16} />
              Biblioteca
            </button>
          )}
        </div>
      )}
      {view === "library" && (
        <Library
          active={saved.background.id}
          edit={edit}
          apply={activate}
          removed={remove}
        />
      )}
      {view === "edit" && (
        <section className="studio-stage">
          <div className="design-canvas">
            <LivePattern design={draft.design} />
            <div className="stage-actions">
              <button
                aria-label={
                  reduced
                    ? "Movimiento reducido"
                    : appearance.paused
                      ? "Reanudar animación"
                      : "Pausar animación"
                }
                disabled={reduced}
                onClick={() =>
                  preview({ ...appearance, paused: !appearance.paused })
                }
              >
                {reduced || appearance.paused ? (
                  <Play size={16} />
                ) : (
                  <Pause size={16} />
                )}
              </button>
              {previewButtons}
            </div>
            <strong className="design-caption">{primary.name}</strong>
          </div>
          <div className="roll-actions">
            <button onClick={roll}>
              <Dices size={18} />
              Sorpréndeme
            </button>
            <button
              aria-label="Deshacer último cambio aleatorio"
              disabled={!previous}
              onClick={() => previous && change(previous)}
            >
              <Undo2 size={17} />
            </button>
          </div>
        </section>
      )}
      <div hidden={view !== "edit"} className="studio-controls" ref={controls}>
        <Controls
          key={revision}
          draft={draft}
          change={change}
          reset={reset}
          toggle={toggle}
          locks={locks}
        />
      </div>
      {view === "edit" && (
        <div className="studio-save">
          {error ? (
            <span role="alert">{error}</span>
          ) : (
            message && (
              <span role="status">
                <Check size={15} />
                {message}
              </span>
            )
          )}
          <input
            ref={input}
            aria-label="Nombre del diseño"
            placeholder="Nombre del diseño"
            maxLength={maxName}
            value={name}
            onChange={(e) => {
              setName(e.target.value);
              setMessage("");
              setError("");
            }}
          />
          {source && (
            <button
              onClick={() => {
                reset({ design: single("rose"), palette: draft.palette });
                setSource(undefined);
                setName("");
              }}
            >
              Nuevo
            </button>
          )}
          <button onClick={() => save(false)}>Guardar</button>
          <button className="primary" onClick={() => save(true)}>
            Guardar y aplicar
          </button>
        </div>
      )}
    </div>
  );
}
