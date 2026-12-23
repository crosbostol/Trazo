import { test } from "node:test";
import assert from "node:assert/strict";
import { generators } from "../frontend/src/themes/procedural/catalog.ts";
import { inspectDesign } from "../frontend/src/themes/procedural/design.ts";
import {
  single,
  compose,
  composition,
  surprise,
  maxLines,
} from "../frontend/src/themes/studio/composer.ts";

test("all families switch between valid compositions within shared budgets", () => {
  for (const { id } of generators) {
    let design = single(id);
    design.layers[0].lines = 24;
    for (const kind of ["modulate", "overlay", "single"]) {
      design = compose(design, kind);
      assert.equal(composition(design), kind);
      const [a, b] = design.layers;
      assert.ok(a.lines <= maxLines(a, b));
      inspectDesign(design);
    }
  }
});

test("a surprise respects palette, family-specific parameters, motion and whole-layer locks", () => {
  const design = compose(single("sine"), "overlay");
  const draft = { design, palette: "marea" };
  const original = structuredClone(draft);
  const locks = new Set(["palette", "0.param.amplitude", "0.seconds", "1.all"]);
  const next = surprise(draft, locks, () => 0.85);
  assert.deepEqual(draft, original);
  const [a, b] = next.design.layers;
  assert.equal(next.palette, draft.palette);
  assert.equal(a.family, "sine");
  assert.equal(a.parameters.amplitude, design.layers[0].parameters.amplitude);
  assert.notEqual(
    a.parameters.frequency,
    design.layers[0].parameters.frequency,
  );
  assert.equal(a.motion.seconds, design.layers[0].motion.seconds);
  assert.deepEqual(b, design.layers[1]);
});

test("a locked base allows changing only the secondary wave", () => {
  const design = compose(single("rose"), "modulate");
  const next = surprise(
    { design, palette: "ritmo" },
    new Set(["0.all", "0.wave.frequency", "0.influence"]),
    () => 0.1,
  );
  const layer = next.design.layers[0],
    base = design.layers[0];
  assert.deepEqual(
    { ...layer, modulation: null },
    { ...base, modulation: null },
  );
  assert.equal(
    layer.modulation.parameters.frequency,
    base.modulation.parameters.frequency,
  );
  assert.equal(layer.modulation.influence, base.modulation.influence);
  assert.notEqual(
    layer.modulation.parameters.amplitude,
    base.modulation.parameters.amplitude,
  );
});

test("repeatable random trials honor constraints and never mutate the original", () => {
  let seed = 853;
  const random = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
  for (const { id } of generators)
    for (const kind of ["single", "overlay", "modulate"]) {
      const draft = { palette: "alba", design: compose(single(id), kind) };
      for (let i = 0; i < 30; i++) {
        const result = surprise(
          draft,
          new Set(i % 2 ? ["0.family", "0.kind"] : []),
          random,
        );
        inspectDesign(result.design);
        assert.equal(composition(result.design), kind);
      }
    }
});
