import { test } from "node:test";
import assert from "node:assert/strict";
import {
  readPreference,
  savePreference,
  themes,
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

test("only the theme and pause preference are saved on this browser", (t) => {
  const data = new Map();
  storage(t, () => ({
    getItem: (key) => data.get(key),
    setItem: (key, value) => data.set(key, value),
  }));
  assert.deepEqual(
    themes.map(({ id }) => id),
    ["ritmo", "marea", "orbita", "pulso", "impulso", "alba"],
  );
  for (const { id: theme } of themes) {
    for (const paused of [true, false]) {
      const expected = { theme, paused };
      assert.equal(savePreference({ ...expected, extra: "ignored" }), true);
      assert.deepEqual(
        [...data.values()].map((value) => JSON.parse(value)),
        [expected],
      );
      assert.deepEqual(readPreference(), expected);
    }
  }
});

test("missing, malformed or unknown preferences revert to Ritmo", (t) => {
  let value;
  storage(t, () => ({ getItem: () => value }));
  for (value of [
    null,
    "broken",
    "false",
    "{}",
    '{"theme":"marea","paused":1}',
    '{"theme":"invalid","paused":true}',
  ]) {
    assert.deepEqual(readPreference(), { theme: "ritmo", paused: false });
  }
});

test("blocked storage does not prevent the app from opening", (t) => {
  storage(t, () => {
    throw new Error("Storage disabled");
  });
  assert.deepEqual(readPreference(), { theme: "ritmo", paused: false });
  assert.equal(savePreference({ theme: "marea", paused: true }), false);
});
