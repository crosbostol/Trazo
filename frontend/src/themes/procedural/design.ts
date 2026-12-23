import {
  generatorFor,
  initialParameters,
  type FamilyId,
  type Parameters,
  type Motion,
} from "./catalog.ts";

export const limits = {
  layers: 2,
  functions: 2,
  lines: 24,
  samples: 256,
  points: 4096,
  work: 6144,
  minimumSamples: 128,
  opacity: 0.3,
  bytes: 32 * 1024,
} as const;

export interface Layer {
  family: FamilyId;
  parameters: Parameters;
  modulation: null | {
    family: "sine";
    parameters: Parameters;
    influence: number;
  };
  lines: number;
  scale: number;
  rotation: number;
  opacity: number;
  strokeWidth: number;
  motion: { kind: Motion; seconds: number; direction: 1 | -1 };
}

export interface Design {
  schemaVersion: 1;
  generatorVersion: 1;
  layers: Layer[];
}

export function createLayer(family: FamilyId): Layer {
  const { recommended } = generatorFor(family);
  return {
    family,
    parameters: initialParameters(family),
    modulation: null,
    lines: recommended.lines,
    scale: 1,
    rotation: recommended.rotation,
    opacity: 0.23,
    strokeWidth: 1.3,
    motion: {
      kind: recommended.motion,
      seconds: recommended.motion === "rotate" ? 90 : 18,
      direction: 1,
    },
  };
}

function requireDesign(ok: unknown, message: string): asserts ok {
  if (!ok) throw new Error(message);
}

function fields(
  input: unknown,
  keys: string[],
): asserts input is Record<string, unknown> {
  requireDesign(
    input !== null &&
      typeof input === "object" &&
      Object.getPrototypeOf(input) === Object.prototype &&
      Object.keys(input).length === keys.length &&
      keys.every((key) => Object.hasOwn(input, key)),
    "Estructura de diseño inválida.",
  );
}

function numeric(
  value: unknown,
  min: number,
  max: number,
  step?: number,
): asserts value is number {
  requireDesign(
    typeof value === "number" &&
      Number.isFinite(value) &&
      value >= min &&
      value <= max,
    "Valor fuera del intervalo permitido.",
  );
  if (step !== undefined) {
    const units = (value - min) / step;
    requireDesign(
      Math.abs(units - Math.round(units)) < 1e-8,
      "Incremento de parámetro inválido.",
    );
  }
}

function validateParameters(id: unknown, input: unknown) {
  const generator = generatorFor(id);
  fields(input, Object.keys(generator.controls));
  const values: Parameters = {};
  for (const [key, control] of Object.entries(generator.controls)) {
    const value = input[key];
    numeric(value, control.min, control.max, control.step);
    if (Number.isInteger(control.step))
      requireDesign(Number.isInteger(value), "Se espera un entero.");
    values[key] = value;
  }
  const error = generator.constraint?.(values);
  if (error) throw new Error(error);
  return generator;
}

function validateLayer(input: unknown): asserts input is Layer {
  fields(input, [
    "family",
    "parameters",
    "modulation",
    "lines",
    "scale",
    "rotation",
    "opacity",
    "strokeWidth",
    "motion",
  ]);
  const generator = validateParameters(input.family, input.parameters);
  numeric(input.lines, 1, limits.lines);
  requireDesign(Number.isInteger(input.lines), "Cantidad de líneas inválida.");
  numeric(input.scale, 0.25, 1.5);
  numeric(input.rotation, -180, 180);
  numeric(input.opacity, 0, limits.opacity);
  numeric(input.strokeWidth, 0.5, 3);
  const { motion, modulation } = input;
  fields(motion, ["kind", "seconds", "direction"]);
  requireDesign(
    generator.motions.some((kind) => kind === motion.kind),
    "Movimiento incompatible.",
  );
  numeric(motion.seconds, 6, 180);
  requireDesign(
    motion.direction === 1 || motion.direction === -1,
    "Dirección inválida.",
  );
  if (modulation !== null) {
    fields(modulation, ["family", "parameters", "influence"]);
    requireDesign(modulation.family === "sine", "Modulación incompatible.");
    validateParameters(modulation.family, modulation.parameters);
    numeric(modulation.influence, 0, 1);
  }
}

// Budget every rendered copy even when the SVG can reuse its source path.
export function inspectDesign(input: unknown) {
  fields(input, ["schemaVersion", "generatorVersion", "layers"]);
  requireDesign(
    input.schemaVersion === 1 && input.generatorVersion === 1,
    "Versión de diseño incompatible.",
  );
  requireDesign(
    Array.isArray(input.layers) &&
      input.layers.length >= 1 &&
      input.layers.length <= limits.layers,
    "Cantidad de capas inválida.",
  );
  const layers: Layer[] = [];
  let lines = 0,
    functions = 0,
    weight = 0;
  for (const layer of input.layers) {
    validateLayer(layer);
    layers.push(layer);
    const extra = layer.modulation ? 1 : 0;
    functions += 1 + extra;
    lines += layer.lines;
    weight += layer.lines * (generatorFor(layer.family).weight + extra);
  }
  requireDesign(
    functions <= limits.functions && lines <= limits.lines,
    "Se excede el límite de funciones o líneas.",
  );
  const samples = Math.min(
    limits.samples,
    Math.floor(limits.points / lines),
    Math.floor(limits.work / weight),
  );
  requireDesign(
    samples >= limits.minimumSamples,
    "Reduce las líneas para conservar el detalle.",
  );
  const design: Design = { schemaVersion: 1, generatorVersion: 1, layers };
  return {
    design,
    budget: {
      functions,
      lines,
      samples,
      points: lines * samples,
      work: weight * samples,
    },
  };
}

export function parseDesign(json: string): Design {
  requireDesign(
    json.length <= limits.bytes &&
      new TextEncoder().encode(json).length <= limits.bytes,
    "Diseño demasiado grande.",
  );
  return inspectDesign(JSON.parse(json)).design;
}
