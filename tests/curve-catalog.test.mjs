import { test } from "node:test";
import assert from "node:assert/strict";
import {
  generators,
  generatorFor,
  initialParameters,
} from "../frontend/src/themes/procedural/catalog.ts";

test("stable families expose complete controls, valid presets and supported operations", () => {
  const ids = new Set(generators.map((g) => g.id));
  assert.equal(ids.size, generators.length);
  for (const id of [
    "sine",
    "archimedean",
    "logarithmic",
    "rose",
    "lissajous",
    "lemniscate",
    "cardioid",
    "hypocycloid",
    "epicycloid",
    "hypotrochoid",
    "epitrochoid",
    "gielis",
  ])
    assert.ok(ids.has(id));
  for (const g of generators) {
    assert.ok(
      g.name && g.description && g.motions.includes(g.recommended.motion),
    );
    assert.ok(["radial", "vertical"].includes(g.modulation));
    assert.equal(g.constraint?.(initialParameters(g.id)), undefined);
    for (const c of Object.values(g.controls)) {
      assert.ok(
        c.label && c.step > 0 && c.initial >= c.min && c.initial <= c.max,
      );
    }
  }
  assert.throws(() => generatorFor("__proto__"));
});

test("all parameter corners are finite, bounded, continuous and respect closure", () => {
  for (const g of generators) {
    const corners = Object.entries(g.controls).reduce(
      (cases, [key, c]) =>
        cases.flatMap((values) =>
          [c.min, c.initial, c.max].map((value) => ({
            ...values,
            [key]: value,
          })),
        ),
      [{}],
    );
    for (const values of corners) {
      if (g.constraint?.(values)) continue;
      const start = g.point(0, values);
      let last = start,
        length = 0;
      for (let i = 1; i <= 256; i++) {
        const [x, y] = g.point(i / 256, values);
        assert.ok(Math.hypot(x, y) <= 1.5, g.id);
        const step = Math.hypot(x - last[0], y - last[1]);
        assert.ok(step < 0.45, g.id);
        length += step;
        last = [x, y];
      }
      assert.ok(length > 1, g.id);
      assert.equal(
        Math.hypot(start[0] - last[0], start[1] - last[1]) < 1e-8,
        g.closed,
        g.id,
      );
    }
  }
});

test("canonical samples distinguish waves, spiral laws and rolling circles", () => {
  const sample = (id, t, overrides = {}) =>
    generatorFor(id).point(t, { ...initialParameters(id), ...overrides });
  assert.deepEqual(sample("sine", 0.25, { frequency: 1 }), [-0.5, 0.55]);
  assert.ok(Math.abs(Math.hypot(...sample("archimedean", 0.5)) - 0.56) < 1e-9);
  assert.ok(
    Math.abs(Math.hypot(...sample("logarithmic", 0.5)) - Math.exp(-1.25)) <
      1e-9,
  );
  for (const prefix of ["epi", "hypo"]) {
    assert.deepEqual(
      sample(prefix + "cycloid", 0.31),
      sample(prefix + "trochoid", 0.31, { reach: 1 }),
    );
  }
  assert.notDeepEqual(sample("hypocycloid", 0.31), sample("epicycloid", 0.31));
});
