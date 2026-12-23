import { generatorFor, type Point } from "./catalog.ts";
import { inspectDesign, type Layer } from "./design.ts";

function curve(layer: Layer, samples: number) {
  const generator = generatorFor(layer.family);
  const mod = layer.modulation;
  const wave = mod && generatorFor(mod.family);
  const points: Point[] = [];
  let extent = 0;
  for (let i = 0; i < samples; i++) {
    // Closed paths omit the duplicate endpoint. SVG supplies the last segment.
    const t = i / (generator.closed ? samples : samples - 1);
    let [x, y] = generator.point(t, layer.parameters);
    if (mod && wave) {
      const [, signal] = wave.point(t, mod.parameters);
      const amount = 0.32 * mod.influence * signal;
      if (generator.modulation === "vertical") y += amount;
      else {
        x *= 1 + amount;
        y *= 1 + amount;
      }
    }
    if (!Number.isFinite(x) || !Number.isFinite(y))
      throw new Error("Coordenadas no finitas.");
    extent = Math.max(extent, Math.abs(x), Math.abs(y));
    points.push([x, y]);
  }
  if (extent < 1e-8) throw new Error("Curva sin extensión.");
  // Preserve aspect ratio on centered curves and absolute amplitude on waves.
  const span = generator.frame === "span";
  const width = span ? 920 : 260 / extent;
  const height = span ? 148 : width;
  const coordinates = points.map(
    ([x, y]) => (x * width).toFixed(2) + " " + (y * height).toFixed(2),
  );
  const path = "M" + coordinates.join("L") + (generator.closed ? "Z" : "");
  const copies = Array.from({ length: layer.lines }, (_, i) => {
    const fraction = layer.lines === 1 ? 0 : i / (layer.lines - 1);
    if (span) return `translate(0 ${(i - (layer.lines - 1) / 2) * 14})`;
    return `rotate(${fraction * 32}) scale(${1 - fraction * 0.38})`;
  });
  return { path, copies, origin: span ? "600 205" : "902 212" };
}

export function generateDesign(input: unknown) {
  const { design, budget } = inspectDesign(input);
  return {
    budget,
    layers: design.layers.map((layer) => ({
      ...curve(layer, budget.samples),
      scale: layer.scale,
      rotation: layer.rotation,
      opacity: layer.opacity,
      strokeWidth: layer.strokeWidth,
      motion: layer.motion,
    })),
  };
}
