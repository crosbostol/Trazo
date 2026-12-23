import { presets, type PresetId } from "../preference.ts";
import {
  generatorFor,
  generators,
  initialParameters,
  type FamilyId,
  type Parameters,
} from "../procedural/catalog.ts";
import {
  createLayer,
  inspectDesign,
  limits,
  type Design,
  type Layer,
} from "../procedural/design.ts";

export type Draft = { design: Design; palette: PresetId };
export type Composition = "single" | "overlay" | "modulate";

export function single(family: FamilyId): Design {
  return {
    schemaVersion: 1,
    generatorVersion: 1,
    layers: [createLayer(family)],
  };
}

export function composition(design: Design): Composition {
  if (design.layers.length === 2) return "overlay";
  return design.layers[0].modulation ? "modulate" : "single";
}

export function compose(design: Design, kind: Composition): Design {
  if (composition(design) === kind) return design;
  const primary = { ...design.layers[0], modulation: null } as Layer;
  const layers = [primary];
  if (kind === "overlay") {
    const secondary = createLayer(
      primary.family === "rose" ? "archimedean" : "rose",
    );
    secondary.motion.direction = -1;
    secondary.scale = 0.7;
    primary.lines = Math.min(primary.lines, limits.lines - 1);
    secondary.lines = Math.min(secondary.lines, limits.lines - primary.lines);
    layers.push(secondary);
  }
  if (kind === "modulate") {
    primary.modulation = {
      family: "sine",
      parameters: { ...initialParameters("sine"), frequency: 6 },
      influence: 0.7,
    };
    primary.lines = Math.min(primary.lines, maxLines(primary));
  }
  return { ...design, layers };
}

export function maxLines(layer: Layer, other?: Layer) {
  const weight = generatorFor(layer.family).weight + (layer.modulation ? 1 : 0);
  const otherWork = other ? generatorFor(other.family).weight * other.lines : 0;
  return Math.min(
    limits.lines - (other?.lines ?? 0),
    Math.floor((limits.work / limits.minimumSamples - otherWork) / weight),
  );
}

export function setFamily(layer: Layer, family: FamilyId): Layer {
  const next = createLayer(family);
  next.modulation = layer.modulation;
  next.lines = Math.min(layer.lines, maxLines(next));
  return next;
}

export function surprise(
  { design, palette }: Draft,
  locks: ReadonlySet<string>,
  random = Math.random,
): Draft {
  const pick = <T>(items: readonly T[]) =>
    items[Math.floor(random() * items.length)];
  const range = (min: number, max: number, step = 1) =>
    Number(
      (
        min +
        step * Math.floor(random() * (1 + Math.round((max - min) / step)))
      ).toFixed(4),
    );
  function rollParameters(
    family: FamilyId,
    values: Parameters,
    prefix: string,
  ) {
    const controls = generatorFor(family).controls;
    return Object.fromEntries(
      Object.entries(controls).map(([name, c]) => [
        name,
        locks.has(prefix + name) ? values[name] : range(c.min, c.max, c.step),
      ]),
    );
  }
  function rollLayer(layer: Layer, index: number): Layer {
    const prefix = index + ".";
    const locked = (field: string) => locks.has(prefix + field);
    const fixed = locked("all");
    const modulation =
      layer.modulation &&
      (locked("modulation")
        ? layer.modulation
        : {
            ...layer.modulation,
            parameters: rollParameters(
              "sine",
              layer.modulation.parameters,
              prefix + "wave.",
            ),
            influence: locked("influence")
              ? layer.modulation.influence
              : range(0.25, 1, 0.05),
          });
    if (fixed) return { ...layer, modulation };
    // A locked family-specific parameter also pins the family that defines it.
    const keepFamily =
      locked("family") ||
      Object.keys(layer.parameters).some((name) => locked("param." + name));
    const available = generators.filter(
      (g) =>
        !locked("kind") ||
        generatorFor(g.id).motions.includes(layer.motion.kind),
    );
    const family = keepFamily ? layer.family : pick(available).id;
    const generator = generatorFor(family);
    const parameters = rollParameters(
      family,
      layer.parameters,
      prefix + "param.",
    );
    const kind = locked("kind")
      ? layer.motion.kind
      : pick(generator.motions.filter((kind) => kind !== "still"));
    return {
      family,
      parameters,
      modulation,
      scale: locked("scale") ? layer.scale : range(0.65, 1.2, 0.05),
      lines: locked("lines") ? layer.lines : range(3, 10),
      rotation: locked("rotation") ? layer.rotation : range(-90, 90, 5),
      opacity: locked("opacity") ? layer.opacity : range(0.15, 0.3, 0.01),
      strokeWidth: locked("strokeWidth")
        ? layer.strokeWidth
        : range(1, 2.2, 0.1),
      motion: {
        kind,
        seconds: locked("seconds") ? layer.motion.seconds : range(16, 100),
        direction: locked("direction")
          ? layer.motion.direction
          : pick([1, -1] as const),
      },
    };
  }
  // Respect locks even when only a subset of the catalog's combinations is valid.
  for (let i = 0; i < 32; i++) {
    const candidate = { ...design, layers: design.layers.map(rollLayer) };
    try {
      inspectDesign(candidate);
      return {
        design: candidate,
        palette: locks.has("palette") ? palette : pick(presets).id,
      };
    } catch {
      /* Try another bounded sample. */
    }
  }
  throw new Error(
    "Libera algún parámetro para obtener una combinación válida.",
  );
}
