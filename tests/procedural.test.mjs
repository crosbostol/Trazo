import { test } from "node:test";
import assert from "node:assert/strict";
import {
  generators,
  initialParameters,
} from "../frontend/src/themes/procedural/catalog.ts";
import {
  createLayer,
  inspectDesign,
  limits,
  parseDesign,
} from "../frontend/src/themes/procedural/design.ts";
import { generateDesign } from "../frontend/src/themes/procedural/geometry.ts";

const design = (...layers) => ({
  schemaVersion: 1,
  generatorVersion: 1,
  layers,
});
const modulate = (family, influence) => ({
  ...createLayer(family),
  modulation: {
    family: "sine",
    parameters: { ...initialParameters("sine"), phase: 90, frequency: 5 },
    influence,
  },
});

test("all families reproduce from final parameters, with independent overlays and bounded paths", () => {
  for (const a of generators) {
    for (const b of generators) {
      const first = createLayer(a.id),
        second = createLayer(b.id);
      second.motion.direction = -1;
      second.scale = 0.5;
      second.opacity = 0.1;
      const source = design(first, second);
      const result = generateDesign(source);
      assert.deepEqual(
        result,
        generateDesign(parseDesign(JSON.stringify(source))),
      );
      assert.equal(result.layers[1].motion.direction, -1);
      assert.equal(result.layers[1].scale, 0.5);
      assert.equal(result.layers[1].opacity, 0.1);
      assert.equal(result.budget.functions, 2);
      for (const [index, layer] of result.layers.entries()) {
        const family = index === 0 ? a : b;
        assert.equal(layer.path.endsWith("Z"), family.closed);
        assert.match(layer.path, /^M[-.0-9 L]+Z?$/);
        assert.equal(layer.path.split("L").length, result.budget.samples);
        assert.equal(layer.copies.length, source.layers[index].lines);
      }
    }
  }
});

test("real modulation preserves zero influence, modifies all families and adds two waves linearly", () => {
  for (const { id } of generators) {
    const path = (layer) => generateDesign(design(layer)).layers[0].path;
    assert.equal(path(createLayer(id)), path(modulate(id, 0)));
    assert.notEqual(path(createLayer(id)), path(modulate(id, 1)));
    assert.notEqual(path(modulate(id, 0.5)), path(modulate(id, 1)));
    if (id === "sine") {
      const y = (influence) =>
        Number(path(modulate(id, influence)).split("L")[0].split(" ")[1]);
      assert.equal(y(0), 0);
      assert.ok(Math.abs(y(0.5) - 0.32 * 0.5 * 0.55 * 148) < 0.01);
      assert.ok(Math.abs(y(1) - 0.32 * 0.55 * 148) < 0.01);
    }
  }
});

test("global samples, line and weighted evaluation budgets precede generation", () => {
  const wave = { ...createLayer("sine"), lines: 12 };
  const { budget } = generateDesign(design(wave, wave));
  assert.equal(budget.lines, 24);
  assert.equal(budget.samples, 170);
  assert.equal(budget.points, 4080);
  assert.throws(() => generateDesign(design(wave, { ...wave, lines: 13 })));
  assert.throws(() => generateDesign(design(wave, wave, wave)));
  assert.throws(() => generateDesign(design(wave, modulate("rose", 0.5))));
  const heavy = { ...modulate("gielis", 1), lines: 16 };
  const measured = inspectDesign(design(heavy)).budget;
  assert.equal(measured.samples, limits.minimumSamples);
  assert.equal(measured.work, limits.work);
  assert.throws(() => generateDesign(design({ ...heavy, lines: 17 })));
  for (const { id } of generators) {
    const { budget } = generateDesign(
      design({ ...createLayer(id), lines: 24 }),
    );
    assert.ok(budget.points <= limits.points && budget.work <= limits.work);
  }
});

test("strict validation rejects unsafe or non-reproducible input", () => {
  const base = createLayer("sine");
  for (const bad of [
    null,
    {},
    design(),
    { ...design(base), schemaVersion: 2 },
    { ...design(base), generatorVersion: 2 },
    { ...design(base), palette: "ritmo" },
    { ...design(base), html: "<script>" },
    { layers: Array(2), generatorVersion: 1, schemaVersion: 1 },
  ])
    assert.throws(() => generateDesign(bad));
  for (const patch of [
    { family: "__proto__" },
    { family: "constructor" },
    { family: "<svg/>" },
    { href: "https://invalid.test" },
    { path: "M0 0" },
    { code: "alert(1)" },
    { lines: 1.5 },
    { lines: 0 },
    { opacity: 0.301 },
    { rotation: Infinity },
    { scale: NaN },
    { strokeWidth: -1 },
    { parameters: { ...base.parameters, frequency: 1.000000001 } },
    { parameters: { ...base.parameters, amplitude: "Math.sin(t)" } },
    { parameters: { ...base.parameters, phase: undefined } },
    { motion: { ...base.motion, kind: "rotate" } },
    { motion: { ...base.motion, direction: 0 } },
    { motion: { ...base.motion, seconds: 5 } },
    { modulation: { ...modulate("sine", 1).modulation, family: "rose" } },
    { modulation: { ...modulate("sine", 1).modulation, modulation: {} } },
    { modulation: { ...modulate("sine", 1).modulation, parameters: {} } },
    modulate("rose", 1.1),
    {
      ...createLayer("lissajous"),
      parameters: { horizontal: 2, vertical: 4, phase: 35 },
    },
    { ...createLayer("gielis"), parameters: { symmetry: 4, exponent: 0 } },
  ])
    assert.throws(
      () => generateDesign(design({ ...base, ...patch })),
      JSON.stringify(patch),
    );
  assert.throws(() => parseDesign("{"));
  assert.throws(() =>
    parseDesign(" ".repeat(limits.bytes) + JSON.stringify(design(base))),
  );
  assert.throws(() =>
    parseDesign(
      JSON.stringify(design(base)).replace(
        '"layers"',
        '"__proto__":{},"layers"',
      ),
    ),
  );
});
