import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { Sparkles, Check, Eye, Palette, Pause, Play, X } from "lucide-react";
import {
  type Preference,
  presets,
  presetPreference,
  type PresetId,
} from "./preference";
import { useTheme } from "./themeContext";
import "./selector.css";

const Studio = lazy(() => import("./studio/Studio"));

function Swatch({ id }: { id: PresetId }) {
  return (
    <svg
      className="swatch"
      viewBox="0 0 110 80"
      fill="none"
      stroke="currentColor"
      aria-hidden="true"
    >
      {Array.from({ length: 8 }, (_, i) => {
        const offset = i * 6;
        switch (id) {
          case "ritmo":
            return (
              <path key={i} d={`M${i * 9} 90 Q145 -40 20 ${-45 + offset}`} />
            );
          case "marea":
            return (
              <path
                key={i}
                transform={`translate(0 ${offset})`}
                d="M-10 25 C35 66 60 -22 122 22"
              />
            );
          case "orbita":
            return (
              <ellipse
                key={i}
                cx="65"
                cy="37"
                rx={50 - i * 2}
                ry="21"
                transform={`rotate(${i * 16 - 90} 65 37)`}
              />
            );
          case "pulso":
            return <circle key={i} cx="78" cy="55" r={7 + offset} />;
          case "impulso":
            return (
              <path
                key={i}
                transform={`translate(${offset} 0)`}
                d="M-20 87 Q45 58 74 -16"
              />
            );
          case "alba":
            return <circle key={i} cx="51" cy="83" r={22 + offset} />;
        }
      })}
    </svg>
  );
}

export default function ThemeSelector() {
  const dialog = useRef<HTMLDialogElement>(null);
  const { appearance, preview, apply, reduced } = useTheme();
  const [studio, setStudio] = useState(false);
  const editor = useRef<{ leave: () => void }>(null);
  const createButton = useRef<HTMLButtonElement>(null);
  const [customize, setCustomize] = useState(false);
  const { palette, background } = appearance;
  const [compact, setCompact] = useState(false);
  const [temporary, setTemporary] = useState(false);
  useEffect(() => () => preview(null), [preview]);

  function confirm(value: Preference) {
    setTemporary(!apply(value));
    dialog.current?.close();
    setStudio(false);
  }
  function back() {
    setStudio(false);
    requestAnimationFrame(() => createButton.current?.focus());
  }
  function cancel() {
    preview(null);
    dialog.current?.close();
  }

  return (
    <>
      <button
        className="theme-trigger"
        aria-label="Apariencia"
        aria-haspopup="dialog"
        title="Apariencia"
        onClick={() => {
          setCustomize(palette !== background.id);
          dialog.current?.showModal();
        }}
      >
        <Palette size={18} /> <span>Apariencia</span>
      </button>
      <dialog
        className={
          studio
            ? "studio-shell"
            : compact
              ? "theme-dialog compact"
              : "theme-dialog"
        }
        onClose={() => setCompact(false)}
        ref={dialog}
        aria-labelledby={studio ? "studio-title" : "appearance-title"}
        onCancel={(event) => {
          event.preventDefault();
          if (studio && editor.current) editor.current.leave();
          else if (studio) back();
          else cancel();
        }}
      >
        {studio ? (
          <Suspense fallback={<p role="status">Abriendo el editor…</p>}>
            <Studio ref={editor} back={back} confirm={confirm} />
          </Suspense>
        ) : (
          <>
            <div className="theme-heading">
              <h2 id="appearance-title">Apariencia</h2>
              <button aria-label="Cerrar sin aplicar" onClick={cancel}>
                <X size={20} />
              </button>
            </div>
            <div
              className="theme-mode"
              role="group"
              aria-label="Modo de selección"
            >
              <button
                aria-pressed={!customize}
                onClick={() => setCustomize(false)}
              >
                Temas
              </button>
              <button
                aria-pressed={customize}
                onClick={() => setCustomize(true)}
              >
                Personalizar
              </button>
            </div>
            {customize && (
              <fieldset className="palette-options">
                <legend>
                  Paleta{" "}
                  <span>
                    {presets.find((item) => item.id === palette)?.color}
                  </span>
                </legend>
                {presets.map(({ id, color }) => (
                  <label key={id} data-theme={id} title={color}>
                    <input
                      className="sr-only"
                      type="radio"
                      name="palette"
                      aria-label={color}
                      value={id}
                      checked={palette === id}
                      onChange={() => preview({ ...appearance, palette: id })}
                    />
                    <span>
                      {palette === id && <Check aria-hidden="true" size={16} />}
                    </span>
                  </label>
                ))}
              </fieldset>
            )}
            <fieldset
              className={
                customize ? "theme-options backgrounds" : "theme-options"
              }
            >
              <legend className={customize ? undefined : "sr-only"}>
                {customize ? "Fondo" : "Tema"}
              </legend>
              {presets.map(({ id, name, color }) => {
                const checked =
                  background.id === id && (customize || palette === id);
                return (
                  <label key={id} data-theme={customize ? palette : id}>
                    <input
                      className="sr-only"
                      type="radio"
                      name={customize ? "background" : "theme"}
                      value={id}
                      checked={checked}
                      onChange={() =>
                        preview(
                          customize
                            ? {
                                ...appearance,
                                background: { kind: "preset", id },
                              }
                            : presetPreference(id, appearance.paused),
                        )
                      }
                    />
                    <Swatch id={id} />
                    <strong>{name}</strong>
                    {!customize && <small>{color}</small>}
                    {checked && <Check aria-hidden="true" size={18} />}
                  </label>
                );
              })}
            </fieldset>
            <button
              ref={createButton}
              className="studio-trigger"
              aria-label="Crea tu Trazo"
              onClick={() => setStudio(true)}
            >
              <Sparkles size={17} /> Crea tu Trazo{" "}
              {background.kind === "custom" && <small>· Fondo activo</small>}
            </button>
            <label className="theme-motion">
              {appearance.paused || reduced ? (
                <Pause size={17} />
              ) : (
                <Play size={17} />
              )}
              Pausar animaciones
              <input
                type="checkbox"
                role="switch"
                checked={appearance.paused || reduced}
                disabled={reduced}
                onChange={(event) =>
                  preview({ ...appearance, paused: event.target.checked })
                }
              />
            </label>
            {reduced && (
              <p>El sistema tiene activado el movimiento reducido.</p>
            )}
            <div className="theme-actions">
              <button
                className="theme-preview"
                aria-label={
                  compact ? "Volver a los temas" : "Ver tema en el diario"
                }
                title={compact ? "Volver a los temas" : "Ver tema en el diario"}
                onClick={() => setCompact(!compact)}
              >
                {compact ? <Palette size={18} /> : <Eye size={18} />}
              </button>
              <button onClick={cancel}>Cancelar</button>
              <button className="primary" onClick={() => confirm(appearance)}>
                Aplicar
              </button>
            </div>
          </>
        )}
      </dialog>
      {temporary && (
        <span role="status" className="theme-notice">
          El navegador no permite guardar la preferencia. Se aplicó solo a esta
          sesión.
          <button aria-label="Cerrar aviso" onClick={() => setTemporary(false)}>
            <X size={16} />
          </button>
        </span>
      )}
    </>
  );
}
