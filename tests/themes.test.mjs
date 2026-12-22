import { test } from "node:test";
import assert from "node:assert/strict";
import {
  readPreference,
  savePreference,
  presets,
} from "../frontend/src/themes/preference.ts";

function storage(t, value) {
  const original = Object.getOwnPropertyDescriptor(globalThis, "localStorage");
  Object.defineProperty(globalThis, "localStorage", {
    configurable: true,
    get: value,
  });
  t.after(() => {
    if (original) Object.defineProperty(globalThis, "localStorage", original);
    else delete globalThis.localStorage;
  });
}

const legacyKey = "trazo.appearance.v1";
const key = "trazo.appearance.v2";
const preference = (palette, id, paused = false) => ({
  version: 2,
  palette,
  background: { kind: "preset", id },
  paused,
});

function mockStore(t) {
  const data = new Map();
  storage(t, () => ({
    getItem: (key) => data.get(key),
    setItem: (key, value) => data.set(key, value),
  }));
  return data;
}

test("all 36 combinations round-trip with either motion preference and no unrelated data", (t) => {
  const data = mockStore(t);
  const ids = presets.map(({ id }) => id);
  assert.deepEqual(ids, [
    "ritmo",
    "marea",
    "orbita",
    "pulso",
    "impulso",
    "alba",
  ]);
  for (const palette of ids) {
    for (const id of ids) {
      for (const paused of [true, false]) {
        const expected = preference(palette, id, paused);
        assert.ok(
          savePreference({
            ...expected,
            extra: "ignored",
            background: { ...expected.background, extra: "ignored" },
          }),
        );
        assert.deepEqual([...data.keys()], [key]);
        assert.deepEqual(JSON.parse(data.get(key)), expected);
        assert.deepEqual(readPreference(), expected);
      }
    }
  }
});

test("each original theme migrates in memory, preserving pause until a new combination is applied", (t) => {
  const data = mockStore(t);
  for (const { id } of presets) {
    for (const paused of [true, false]) {
      data.set(legacyKey, JSON.stringify({ theme: id, paused }));
      assert.deepEqual(readPreference(), preference(id, id, paused));
      assert.equal(data.size, 1);
    }
  }
  const selected = preference("ritmo", "orbita", true);
  assert.ok(savePreference(selected));
  assert.deepEqual(readPreference(), selected);
  data.set(key, "broken");
  assert.deepEqual(readPreference(), preference("alba", "alba"));
});

test("invalid versions, backgrounds and palettes recover safely", (t) => {
  const data = mockStore(t);
  const valid = preference("alba", "pulso");
  for (const value of [
    null,
    "broken",
    "false",
    "{}",
    ...[
      { ...valid, version: 3 },
      { ...valid, paused: 1 },
      { ...valid, palette: "unknown" },
      { ...valid, background: null },
      { ...valid, background: { kind: "other", id: "pulso" } },
      preference("alba", "unknown"),
    ].map((v) => JSON.stringify(v)),
  ]) {
    data.set(key, value);
    assert.deepEqual(readPreference(), preference("ritmo", "ritmo"));
  }
  data.clear();
  for (const value of [
    null,
    "broken",
    '{"theme":"marea","paused":1}',
    '{"theme":"invalid","paused":true}',
  ]) {
    data.set(legacyKey, value);
    assert.deepEqual(readPreference(), preference("ritmo", "ritmo"));
  }
});

test("blocked storage does not prevent the app from opening", (t) => {
  storage(t, () => {
    throw new Error("Storage disabled");
  });
  assert.deepEqual(readPreference(), preference("ritmo", "ritmo"));
  assert.equal(savePreference(preference("marea", "orbita", true)), false);
});
