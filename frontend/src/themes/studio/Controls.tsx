import { useState, type ReactNode } from "react";
import { Check, LockKeyhole, LockKeyholeOpen, RotateCcw } from "lucide-react";
import { presets } from "../preference";
import {
  generatorFor,
  generators,
  type FamilyId,
  type Motion,
  type Parameters,
} from "../procedural/catalog";
import { type Layer } from "../procedural/design";
import {
  compose,
  composition,
  maxLines,
  setFamily,
  single,
  type Draft,
  type Composition,
} from "./composer";

const motions: Record<Motion, string> = {
  still: "Quieto",
  breathe: "Respirar",
  drift: "Fluir",
  rotate: "Girar",
};

export default function Controls({
  draft,
  change,
  locks,
  toggle,
  reset,
}: {
  draft: Draft;
  change: (next: Draft) => void;
  locks: Set<string>;
  toggle: (key: string) => void;
  reset: (next: Draft) => void;
}) {
  const [advanced, setAdvanced] = useState(false);
  const [tab, setTab] = useState(0);
  const { design, palette } = draft;
  const mode = composition(design);
  const index = advanced && design.layers[tab] ? tab : 0;
  const layer = design.layers[index];
  const generator = generatorFor(layer.family);
  const prefix = index + ".";
  const fixed = locks.has(prefix + "all");
  const wave = layer.modulation;

  function update(patch: Partial<Layer>) {
    const layers = design.layers.map((l, i) =>
      i === index ? { ...l, ...patch } : l,
    );
    change({ ...draft, design: { ...design, layers } });
  }
  function lock(key: string, label: string) {
    const global = key === "palette";
    const id = global ? key : prefix + key;
    const secondary = key.startsWith("wave.") || key === "influence";
    const inherited =
      !global &&
      (secondary
        ? locks.has(prefix + "modulation")
        : fixed && key !== "all" && key !== "modulation");
    const pinned = inherited || locks.has(id);
    const Icon = pinned ? LockKeyhole : LockKeyholeOpen;
    return (
      <button
        type="button"
        className="pin"
        title={pinned ? "Liberar en Sorpréndeme" : "Conservar en Sorpréndeme"}
        aria-label={"Fijar " + label}
        aria-pressed={pinned}
        disabled={inherited}
        onClick={() => toggle(id)}
      >
        <Icon size={15} />
      </button>
    );
  }
  function field(key: string, label: string, control: ReactNode) {
    return (
      <div key={key} className="studio-field">
        <label>
          {label}
          {control}
        </label>
        {lock(key, label)}
      </div>
    );
  }
  function slider(
    key: string,
    label: string,
    value: number,
    min: number,
    max: number,
    step: number,
    set: (n: number) => void,
    unit = "",
  ) {
    return field(
      key,
      label,
      <>
        <output>
          {Number(value.toFixed(3)).toLocaleString("es-CL")}
          {unit}
        </output>
        <input
          aria-label={label}
          type="range"
          min={min}
          max={max}
          step={step}
          value={value}
          onChange={(e) => set(e.target.valueAsNumber)}
        />
      </>,
    );
  }
  function parameters(
    family: FamilyId,
    values: Parameters,
    set: (p: Parameters) => void,
    mod = false,
  ) {
    const g = generatorFor(family);
    return Object.entries(g.controls).map(([key, c]) => {
      const label = mod ? c.label + " de onda" : c.label;
      const id = (mod ? "wave." : "param.") + key;
      const assign = (value: number) => set({ ...values, [key]: value });
      if (g.constraint && c.max - c.min <= 10) {
        const choices = Array.from(
          { length: c.max - c.min + 1 },
          (_, i) => c.min + i,
        );
        return field(
          id,
          label,
          <select
            value={values[key]}
            onChange={(e) => assign(Number(e.target.value))}
          >
            {choices.map((n) => (
              <option
                key={n}
                disabled={!!g.constraint?.({ ...values, [key]: n })}
                value={n}
              >
                {n}
              </option>
            ))}
          </select>,
        );
      }
      return slider(id, label, values[key], c.min, c.max, c.step, assign);
    });
  }
  function preset(family: FamilyId) {
    setTab(0);
    reset({ ...draft, design: single(family) });
  }

  return (
    <>
      <div className="studio-segment" role="group" aria-label="Modo del editor">
        <button aria-pressed={!advanced} onClick={() => setAdvanced(false)}>
          Simple
        </button>
        <button aria-pressed={advanced} onClick={() => setAdvanced(true)}>
          Avanzado
        </button>
      </div>
      {advanced ? (
        <>
          <label className="composition">
            Composición
            <select
              value={mode}
              onChange={(event) => {
                setTab(0);
                change({
                  ...draft,
                  design: compose(design, event.target.value as Composition),
                });
              }}
            >
              <option value="single">Una geometría</option>
              <option value="overlay">Dos capas</option>
              <option value="modulate">Modular con ondas</option>
            </select>
          </label>
          {mode === "overlay" && (
            <div className="studio-segment" role="group" aria-label="Capa">
              {[0, 1].map((i) => (
                <button
                  key={i}
                  aria-pressed={index === i}
                  onClick={() => setTab(i)}
                >
                  Capa {i + 1}
                </button>
              ))}
            </div>
          )}
          <div className="studio-line">
            <strong>
              {index === 0 ? "Geometría principal" : "Geometría secundaria"}
            </strong>
            {lock(
              "all",
              index === 0 ? "geometría principal" : "geometría secundaria",
            )}
          </div>
        </>
      ) : (
        <div className="starter-list" aria-label="Preajustes">
          <button onClick={() => preset("sine")}>Ondas</button>
          <button onClick={() => preset("rose")}>Pétalos</button>
          <button onClick={() => preset("logarithmic")}>Espiral</button>
        </div>
      )}
      {field(
        "family",
        "Familia",
        <select
          aria-label="Familia"
          value={layer.family}
          onChange={(event) =>
            update(setFamily(layer, event.target.value as FamilyId))
          }
        >
          {generators.map((g) => (
            <option value={g.id} key={g.id}>
              {g.name}
            </option>
          ))}
        </select>,
      )}
      <p className="studio-hint">{generator.description}</p>
      {parameters(layer.family, layer.parameters, (values) =>
        update({ parameters: values }),
      )}
      {slider(
        "lines",
        "Líneas",
        layer.lines,
        1,
        maxLines(layer, design.layers[1 - index]),
        1,
        (lines) => update({ lines }),
      )}
      {advanced && wave && (
        <section className="wave-controls">
          <div className="studio-line">
            <strong>Onda secundaria</strong>
            {lock("modulation", "onda secundaria")}
          </div>
          {slider(
            "influence",
            "Influencia",
            Math.round(wave.influence * 100),
            0,
            100,
            1,
            (influence) =>
              update({ modulation: { ...wave, influence: influence / 100 } }),
            "%",
          )}
          {parameters(
            "sine",
            wave.parameters,
            (values) => update({ modulation: { ...wave, parameters: values } }),
            true,
          )}
        </section>
      )}
      {advanced && (
        <>
          <h3>Movimiento</h3>
          {field(
            "kind",
            "Animación",
            <select
              value={layer.motion.kind}
              onChange={(e) =>
                update({
                  motion: { ...layer.motion, kind: e.target.value as Motion },
                })
              }
            >
              {generator.motions.map((kind) => (
                <option key={kind} value={kind}>
                  {motions[kind]}
                </option>
              ))}
            </select>,
          )}
          {field(
            "direction",
            "Dirección",
            <select
              value={layer.motion.direction}
              onChange={(e) =>
                update({
                  motion: {
                    ...layer.motion,
                    direction: e.target.value === "1" ? 1 : -1,
                  },
                })
              }
            >
              <option value="1">Normal</option>
              <option value="-1">Inversa</option>
            </select>,
          )}
          {slider(
            "seconds",
            "Duración del ciclo",
            layer.motion.seconds,
            6,
            180,
            1,
            (seconds) => update({ motion: { ...layer.motion, seconds } }),
            " s",
          )}
          <h3>Apariencia</h3>
          {slider("scale", "Escala", layer.scale, 0.25, 1.5, 0.01, (scale) =>
            update({ scale }),
          )}
          {slider(
            "rotation",
            "Rotación",
            layer.rotation,
            -180,
            180,
            1,
            (rotation) => update({ rotation }),
            "°",
          )}
          {slider(
            "strokeWidth",
            "Grosor",
            layer.strokeWidth,
            0.5,
            3,
            0.1,
            (strokeWidth) => update({ strokeWidth }),
          )}
          {slider(
            "opacity",
            "Opacidad",
            Math.round(layer.opacity * 100),
            0,
            30,
            1,
            (n) => update({ opacity: n / 100 }),
            "%",
          )}
        </>
      )}
      <div className="studio-line">
        <strong>Paleta</strong>
        {lock("palette", "paleta")}
      </div>
      <fieldset className="palette-options">
        <legend className="sr-only">Paleta del editor</legend>
        {presets.map((p) => (
          <label key={p.id} data-theme={p.id} title={p.color}>
            <input
              className="sr-only"
              type="radio"
              name="studio-palette"
              aria-label={p.color}
              checked={p.id === palette}
              onChange={() => change({ ...draft, palette: p.id })}
            />
            <span>{p.id === palette && <Check size={16} />}</span>
          </label>
        ))}
      </fieldset>
      <p className="studio-hint">
        Usa los candados para conservar valores al pulsar Sorpréndeme.
      </p>
      <button
        className="restore"
        onClick={() => preset(design.layers[0].family)}
      >
        <RotateCcw size={15} />
        Restaurar valores de la familia
      </button>
    </>
  );
}
